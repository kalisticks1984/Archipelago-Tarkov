using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArchipelagoTarkov.Data;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Utils.Cloners;

namespace ArchipelagoTarkov.Game;

/// <summary>
/// The Archipelago merchant's plan for one seed (slot data "merchant", written by the APWorld's merchant.py):
/// the starter pistol, each unlock line's steps, and lines a small game had no room for (sold from the start).
/// </summary>
public sealed class MerchantPlan
{
    public string Starter { get; init; } = "";
    public Dictionary<string, List<List<string>>> Lines { get; init; } = new();
    public List<string> Free { get; init; } = [];
    /// <summary>Per attachment step: gun -> the optic, mount and grip that step adds for it. Empty in older seeds.</summary>
    public List<Dictionary<string, List<string>>> AttachmentSets { get; init; } = [];

    public static MerchantPlan? FromSlotData(JsonElement? slotData)
    {
        if (slotData is not { ValueKind: JsonValueKind.Object } data || !data.TryGetProperty("merchant", out var m)
            || m.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var plan = new MerchantPlan { Starter = m.TryGetProperty("starter", out var s) ? s.GetString() ?? "" : "" };
        if (m.TryGetProperty("lines", out var lines) && lines.ValueKind == JsonValueKind.Object)
        {
            foreach (var line in lines.EnumerateObject())
            {
                plan.Lines[line.Name] = line.Value.EnumerateArray()
                    .Select(step => step.EnumerateArray().Select(t => t.GetString() ?? "").ToList()).ToList();
            }
        }

        if (m.TryGetProperty("attachment_sets", out var sets) && sets.ValueKind == JsonValueKind.Array)
        {
            foreach (var step in sets.EnumerateArray())
            {
                plan.AttachmentSets.Add(step.ValueKind == JsonValueKind.Object
                    ? step.EnumerateObject().ToDictionary(g => g.Name,
                        g => g.Value.EnumerateArray().Select(t => t.GetString() ?? "").ToList())
                    : new Dictionary<string, List<string>>());
            }
        }

        if (m.TryGetProperty("free", out var free) && free.ValueKind == JsonValueKind.Array)
        {
            plan.Free.AddRange(free.EnumerateArray().Select(t => t.GetString() ?? ""));
        }

        return plan;
    }
}

/// <summary>Who is asking for the Archipelago trader's stock, and what they have unlocked.</summary>
/// <param name="Received">Unlock line key -> how many of its items have arrived.</param>
/// <param name="Offers">The offers still sold as checks (a million roubles each).</param>
public sealed record MerchantRequest(PmcData Pmc, MerchantPlan Plan, IReadOnlyDictionary<string, int> Received,
    bool LabUnlocked, IReadOnlyList<MerchantOfferDef> Offers);

/// <summary>
/// With Archipelago contracts the Archipelago trader is the only trader. It starts with a pistol (magazines and its
/// basic ammo), an AI-2, a bandage and a splint. Everything else is unlocked by items: guns (each with a magazine and
/// its basic ammo) and the Progressive lines (ammo per caliber, meds, armor, helmets, backpacks and rigs, food,
/// attachments that fit a gun on sale, keys, stims). The Lab keycard is for sale once The Lab is unlocked.
/// Offer ids are derived from what they sell, so they stay the same between requests (buying needs that); purchase
/// limits refill at every restock (every 15 minutes).
/// </summary>
[Injectable(InjectionType.Singleton)]
public class MerchantStock(TradersTable traders, ItemHelper itemHelper, HandbookHelper handbook, PresetHelper presets,
    ICloner cloner)
{
    /// <summary>Restock every 15 minutes (the end-to-end tests shorten it with ARCHIPELAGO_TRADER_RESTOCK_SECONDS).</summary>
    public static int RestockSeconds { get; } =
        int.TryParse(Environment.GetEnvironmentVariable("ARCHIPELAGO_TRADER_RESTOCK_SECONDS"), out var s) && s > 0 ? s : 15 * 60;

    private const string Hideout = "hideout";
    private const double PriceMarkup = 1.25;
    /// <summary>What each check offer costs, in roubles.</summary>
    public const int OfferPrice = 1_000_000;
    private static readonly MongoId Roubles = new("5449016a4bdc2d6f028b456f");
    private static readonly MongoId AmmoBase = new("5485a8684bdc2da71d8b4567");

    private readonly Dictionary<MongoId, HashSet<MongoId>> _fits = new();
    private readonly object _lock = new();

    /// <summary>The loyalty level player level and standing alone give with a trader (at least 1).</summary>
    public static int EffectiveLevel(TraderBase trader, PmcData pmc)
    {
        var level = pmc.Info?.Level ?? 1;
        var standing = pmc.TradersInfo is not null && pmc.TradersInfo.TryGetValue(trader.Id, out var info) ? info.Standing ?? 0 : 0;
        var reached = 0;
        foreach (var ll in trader.LoyaltyLevels ?? [])
        {
            if ((ll.MinLevel ?? 0) <= level && (ll.MinStanding ?? 0) <= standing + 1e-9 && reached < 4)
            {
                reached++;
            }
            else
            {
                break;
            }
        }

        return Math.Max(1, reached);
    }

    /// <summary>What each line sells per copy received: the limit per restock.</summary>
    private static int LimitFor(string line) => line switch
    {
        _ when line.StartsWith("ammo:") => 300,
        "meds" => 5,
        "armor" or "helmets" or "carry" or "headsets" => 2,
        "food" => 5,
        "attachments" => 3,
        "keys" => 1,
        "stims" => 3,
        _ => 2,
    };

    public TraderAssort Build(MerchantRequest request, TraderAssort merchantBase, TarkovData data)
    {
        var result = new TraderAssort { Items = [], BarterScheme = new(), LoyalLevelItems = new(), NextResupply = merchantBase.NextResupply };
        var sold = new HashSet<MongoId>();
        var plan = request.Plan;
        var catalog = data.Merchant;

        IEnumerable<string> Unlocked(string line) =>
            plan.Lines.TryGetValue(line, out var steps)
                ? steps.Take(request.Received.GetValueOrDefault(line)).SelectMany(step => step)
                : [];

        // Guns: the starter pistol and every unlocked one, each with a magazine and its basic rounds.
        var guns = new List<string> { plan.Starter };
        foreach (var line in plan.Lines.Keys.Where(k => k.StartsWith("weapon")))
        {
            guns.AddRange(Unlocked(line));
        }

        foreach (var gun in guns.Where(g => g.Length == 24).Distinct())
        {
            AddPreset(result, new MongoId(gun), 2, sold);
            if (catalog.GunsByTpl.TryGetValue(gun, out var info))
            {
                if (info.Magazine is { Length: 24 } mag)
                {
                    AddSingle(result, new MongoId(mag), 6, sold);
                }

                foreach (var caliber in info.Calibers)
                {
                    if (catalog.Calibers.TryGetValue(caliber, out var cal) && cal.Base.Length == 24)
                    {
                        AddSingle(result, new MongoId(cal.Base), 300, sold);
                    }
                }
            }
        }

        foreach (var med in catalog.StarterMeds)
        {
            AddSingle(result, new MongoId(med), 5, sold);
        }

        // The Progressive lines.
        var fits = Fits(guns);
        // Attachments: each step's optic, mount and grip for every gun on sale (older seeds: whatever fits one).
        var perGun = plan.AttachmentSets.Count > 0
            ? plan.AttachmentSets.Take(request.Received.GetValueOrDefault("attachments"))
                .SelectMany(step => guns.Distinct().SelectMany(g => step.TryGetValue(g, out var set) ? set : []))
                .ToHashSet()
            : null;
        foreach (var line in plan.Lines.Keys.Where(k => !k.StartsWith("weapon")))
        {
            foreach (var tpl in Unlocked(line).Where(t => t.Length == 24).Select(t => new MongoId(t)))
            {
                if (line == "attachments" && (perGun is not null ? !perGun.Contains(tpl.ToString()) : !fits.Contains(tpl)))
                {
                    continue; // only what goes with a gun on sale
                }

                AddAny(result, tpl, LimitFor(line), sold);
            }
        }

        foreach (var tpl in plan.Free.Where(t => t.Length == 24).Select(t => new MongoId(t)))
        {
            AddAny(result, tpl, itemHelper.IsOfBaseclass(tpl, AmmoBase) ? 300 : 3, sold);
        }

        if (request.LabUnlocked && catalog.LabKeycard.Length == 24)
        {
            AddSingle(result, new MongoId(catalog.LabKeycard), 2, sold);
        }

        // The offers that are checks: one Archipelago Item each, taken away again when bought (TradeBuyPatch).
        foreach (var offer in request.Offers.Where(o => o.StandIn.Length == 24 && LootStandIns.MerchantOffersReady))
        {
            var tpl = new MongoId(offer.StandIn);
            if (!sold.Add(tpl) || !itemHelper.GetItem(tpl).Key)
            {
                continue;
            }

            var id = DerivedId($"offer:{offer.Index}");
            result.Items.Add(new Item
            {
                Id = id,
                Template = tpl,
                ParentId = Hideout,
                SlotId = Hideout,
                Upd = new Upd { StackObjectsCount = 1, BuyRestrictionMax = 1, BuyRestrictionCurrent = 0 },
            });
            result.BarterScheme[id] = [[new BarterScheme { Template = Roubles, Count = OfferPrice }]];
        }

        foreach (var root in result.Items.Where(i => i.ParentId == Hideout))
        {
            result.LoyalLevelItems[root.Id] = 1;
        }

        // Buying re-reads the trader's stored stock (stock and purchase limits): keep the last stock built there.
        if (traders.GetTrader(new MongoId(Contracts.TraderId)) is { } archipelago)
        {
            archipelago.Assort = result;
        }

        return result;
    }

    /// <summary>Every template that fits a slot of one of these guns or of a part of their default build.</summary>
    private HashSet<MongoId> Fits(IEnumerable<string> guns)
    {
        var all = new HashSet<MongoId>();
        lock (_lock)
        {
            foreach (var gun in guns.Where(g => g.Length == 24).Select(g => new MongoId(g)))
            {
                if (!_fits.TryGetValue(gun, out var fits))
                {
                    fits = new HashSet<MongoId>();
                    var parts = new List<MongoId> { gun };
                    parts.AddRange(presets.GetDefaultPreset(gun)?.Items?.Select(i => i.Template) ?? []);
                    var seen = new HashSet<MongoId>();
                    // Two levels down: a mount's own slots take sights and grips.
                    for (var depth = 0; depth < 3 && parts.Count > 0; depth++)
                    {
                        var next = new List<MongoId>();
                        foreach (var part in parts.Where(seen.Add))
                        {
                            foreach (var slot in itemHelper.GetItem(part).Value?.Properties?.Slots ?? [])
                            {
                                foreach (var tpl in (slot.Properties?.Filters ?? []).SelectMany(f => f.Filter ?? []))
                                {
                                    if (fits.Add(tpl))
                                    {
                                        next.Add(tpl);
                                    }
                                }
                            }
                        }

                        parts = next;
                    }

                    _fits[gun] = fits;
                }

                all.UnionWith(fits);
            }
        }

        return all;
    }

    // ------------------------------------------------------------------ offers
    private static readonly HashSet<MongoId> Currencies =
    [
        new("5449016a4bdc2d6f028b456f"), // roubles
        new("5696686a4bdc2da3298b456a"), // dollars
        new("569668774bdc2da2298b4568"), // euros
    ];

    /// <summary>True when every way to pay for the offer is money (not a barter).</summary>
    public static bool IsMoneyOffer(List<List<BarterScheme>>? scheme) =>
        scheme is { Count: > 0 } && scheme.All(option => option.Count > 0 && option.All(p => Currencies.Contains(p.Template)));

    /// <summary>Option trader_barters off: take every barter offer (and its parts) out of an assort.</summary>
    public static TraderAssort RemoveBarters(TraderAssort assort)
    {
        var barters = assort.Items.Where(i => i.ParentId == Hideout
                                              && !IsMoneyOffer(assort.BarterScheme?.GetValueOrDefault(i.Id))).Select(i => i.Id).ToHashSet();
        if (barters.Count == 0)
        {
            return assort;
        }

        // Offer roots and every part under them (parent ids are strings; the roots' parent is "hideout").
        var removed = barters.Select(b => b.ToString()).ToHashSet();
        bool grew;
        do
        {
            grew = false;
            foreach (var item in assort.Items)
            {
                if (item.ParentId is { } parent && removed.Contains(parent) && removed.Add(item.Id.ToString()))
                {
                    grew = true;
                }
            }
        } while (grew);

        assort.Items = assort.Items.Where(i => !removed.Contains(i.Id.ToString())).ToList();
        foreach (var id in barters)
        {
            assort.BarterScheme?.Remove(id);
            assort.LoyalLevelItems?.Remove(id);
        }

        return assort;
    }

    /// <summary>An assembled item (its default preset) when it has one, else the single item.</summary>
    private void AddAny(TraderAssort result, MongoId tpl, int limit, HashSet<MongoId> sold)
    {
        if (presets.GetDefaultPreset(tpl) is not null)
        {
            AddPreset(result, tpl, limit, sold);
        }
        else
        {
            AddSingle(result, tpl, limit, sold);
        }
    }

    /// <summary>An offer for an assembled item (its default preset: a built gun, armor with its plates).</summary>
    private void AddPreset(TraderAssort result, MongoId tpl, int limit, HashSet<MongoId> sold)
    {
        var preset = presets.GetDefaultPreset(tpl);
        if (preset?.Items is not { Count: > 0 } items)
        {
            AddSingle(result, tpl, limit, sold);
            return;
        }

        if (!sold.Add(tpl))
        {
            return;
        }

        var root = items.FirstOrDefault(i => i.Template == tpl) ?? items[0];
        var ids = new Dictionary<string, MongoId>();
        MongoId NewId(MongoId old)
        {
            if (!ids.TryGetValue(old.ToString(), out var id))
            {
                ids[old.ToString()] = id = DerivedId($"preset:{tpl}:{old}");
            }

            return id;
        }

        var offerRoot = cloner.Clone(root)!;
        offerRoot.Id = NewId(root.Id);
        offerRoot.ParentId = Hideout;
        offerRoot.SlotId = Hideout;
        offerRoot.Location = null;
        offerRoot.Upd = new Upd { StackObjectsCount = limit, BuyRestrictionMax = limit, BuyRestrictionCurrent = 0 };
        result.Items.Add(offerRoot);
        foreach (var part in items.Where(i => !ReferenceEquals(i, root)))
        {
            var copy = cloner.Clone(part)!;
            copy.Id = NewId(part.Id);
            copy.ParentId = NewId(new MongoId(part.ParentId!)).ToString();
            result.Items.Add(copy);
        }

        var price = Math.Max(1, Math.Ceiling(items.Sum(i => Math.Max(0, handbook.GetTemplatePrice(i.Template))) * PriceMarkup));
        result.BarterScheme[offerRoot.Id] = [[new BarterScheme { Template = Roubles, Count = price }]];
    }

    /// <summary>An offer for a single item at handbook price.</summary>
    private void AddSingle(TraderAssort result, MongoId tpl, int limit, HashSet<MongoId> sold)
    {
        if (!sold.Add(tpl) || !itemHelper.GetItem(tpl).Key)
        {
            return;
        }

        var id = DerivedId($"single:{tpl}");
        result.Items.Add(new Item
        {
            Id = id,
            Template = tpl,
            ParentId = Hideout,
            SlotId = Hideout,
            Upd = new Upd { StackObjectsCount = limit, BuyRestrictionMax = limit, BuyRestrictionCurrent = 0 },
        });
        var price = Math.Max(1, Math.Ceiling(handbook.GetTemplatePrice(tpl) * PriceMarkup));
        result.BarterScheme[id] = [[new BarterScheme { Template = Roubles, Count = price }]];
    }

    private static MongoId DerivedId(string key)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"archipelago-merchant:{key}"));
        return new MongoId(Convert.ToHexString(hash, 0, 12).ToLowerInvariant());
    }
}
