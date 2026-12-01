using ArchipelagoTarkov.Ap;
using ArchipelagoTarkov.Data;
using ArchipelagoTarkov.Game;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Models.Eft.Match;

namespace ArchipelagoTarkov.Session;

/// <summary>
/// Insurance, healing, barters, kit grace raids and the hideout's progressive station items and supplies.
/// Seeds made before these options existed keep the old behaviour (every fallback below is the old one).
/// </summary>
public sealed partial class ApSession
{
    /// <summary>Hideout area type -> how many of its progressive station items have arrived.</summary>
    private readonly Dictionary<int, int> _stationItems = new();

    // ------------------------------------------------------------------ options
    public bool InsuranceOn => !Active || State.SlotFlag("insurance", true);
    public double InsurancePriceFactor => Active ? Math.Max(0, State.SlotInt("insurance_price", 100)) / 100.0 : 1.0;
    public bool HealingOn => !Active || State.SlotFlag("post_raid_healing", true);
    public bool BartersRemoved => Active && !State.SlotFlag("trader_barters", true);
    public bool StationItemsMode => Active && State.SlotString("hideout_levels") == "items";

    private int KitGraceRaids =>
        Active && State.SlotString("starting_kit") == "replace" ? Math.Max(0, State.SlotInt("kit_grace_raids")) : 0;

    // ------------------------------------------------------------------ kit grace raids
    /// <summary>Set at a grace-raid death; the next equipment removal SPT does for this profile is skipped.</summary>
    public bool KeepGearOnce { get; set; }

    /// <summary>
    /// Raid end, before SPT handles it: with Starting Kit replace, a death in one of the first Kit Grace Raids PMC raids
    /// keeps the gear. Returns true when this raid is one of them.
    /// </summary>
    public bool UseKitGrace(bool isPmc, EndRaidResult? results)
    {
        KeepGearOnce = false;
        if (!isPmc || results?.Result is null || !results.IsPlayerDead())
        {
            return false;
        }

        var grace = KitGraceRaids;
        if (State.PmcRaids >= grace)
        {
            return false;
        }

        KeepGearOnce = true;
        var left = grace - State.PmcRaids - 1;
        Announce(left > 0
            ? $"Grace raid {State.PmcRaids + 1} of {grace}: you keep your gear. {left} more grace raid{(left == 1 ? "" : "s")} left."
            : $"Grace raid {grace} of {grace}: you keep your gear. That was the last one: from now on a death costs your gear.");
        return true;
    }

    // ------------------------------------------------------------------ hideout: built at link
    private bool _hideoutAnnounced;

    /// <summary>The hideout is fully built for a linked profile (both quest modes): build what is missing.</summary>
    private void MaxHideout()
    {
        var built = _game.MaxHideout(ProfileId);
        if (built > 0)
        {
            _profileChanged = true;
            if (!_hideoutAnnounced)
            {
                _hideoutAnnounced = true;
                Announce("Your hideout is fully built for this Archipelago game (it shows after a game restart).");
            }
        }
    }

    // ------------------------------------------------------------------ the Archipelago merchant (contracts)
    public ArchipelagoTarkov.Game.MerchantPlan? MerchantPlan =>
        ContractsMode ? ArchipelagoTarkov.Game.MerchantPlan.FromSlotData(State.SlotData) : null;

    /// <summary>Unlock line key -> how many of its items have arrived.</summary>
    public Dictionary<string, int> MerchantReceived()
    {
        var counts = new Dictionary<string, int>();
        foreach (var received in State.Received)
        {
            if (_data.ItemsById.TryGetValue(received.Item, out var def) && def.Kind is "unlock" or "stock"
                && def.Str("line") is { } line)
            {
                counts[line] = counts.GetValueOrDefault(line) + 1;
            }
        }

        return counts;
    }

    private bool _merchantRefresh;

    /// <summary>True once after the Archipelago trader's stock changed (the client plugin then reloads it).</summary>
    public bool TakeMerchantRefresh()
    {
        var refresh = _merchantRefresh;
        _merchantRefresh = false;
        return refresh;
    }

    private void ReceiveMerchantUnlock(ItemDef def, string from, bool startingItem)
    {
        _merchantRefresh = true;
        if (startingItem || !ContractsMode || def.Str("line") is not { } line)
        {
            return;
        }

        var plan = MerchantPlan;
        var count = MerchantReceived().GetValueOrDefault(line);
        var step = plan is not null && plan.Lines.TryGetValue(line, out var steps) && count >= 1 && count <= steps.Count
            ? steps[count - 1]
            : null;
        if (step is null)
        {
            Announce($"Received {def.Name} {from}. Nothing more to unlock on that line.");
            return;
        }

        var names = step.Take(4).Select(t => SessionManager.Instance?.ItemName(t) ?? t).ToList();
        var more = step.Count > 4 ? $" and {step.Count - 4} more" : "";
        Announce($"Received {def.Name} {from}. The Archipelago trader now sells {string.Join(", ", names)}{more}.");
    }

    // ------------------------------------------------------------------ craftsanity: what each craft sends
    private bool _craftsScouted;

    /// <summary>
    /// Once per connection: ask the server what every check still to do holds (no hints are made), so the tracker,
    /// the contracts and the craft items can say what each one sends.
    /// </summary>
    private void ScoutCrafts()
    {
        if (_craftsScouted)
        {
            return;
        }

        _craftsScouted = true;
        var open = State.SlotLocations.Where(id => !State.Checked.Contains(id) && !State.Scouted.ContainsKey(id)).ToList();
        if (open.Count > 0)
        {
            _client.Send(ApClient.LocationScoutsPacket(open));
        }
        else
        {
            NameCraftItems();
        }
    }

    /// <summary>"Customs Access for Bob" / "Woods Access (yours)" for a scouted check, else null.</summary>
    public string? Sends(long locationId)
    {
        if (!State.Scouted.TryGetValue(locationId, out var held) || held.Length < 2)
        {
            return null;
        }

        var owner = (int)held[1];
        var item = _names.Item(held[0], owner);
        return owner == State.SlotId ? $"{item} (yours)" : $"{item} for {_names.Player(owner)}";
    }

    /// <summary>A tracker line with what the check sends after it.</summary>
    private string WithSends(string text, long locationId) => Sends(locationId) is { } what ? $"{text} - {what}" : text;

    private void OnLocationInfo(System.Text.Json.Nodes.JsonObject packet)
    {
        if (packet["locations"] is not System.Text.Json.Nodes.JsonArray locations)
        {
            return;
        }

        foreach (var node in locations)
        {
            if (node is System.Text.Json.Nodes.JsonObject loc && loc["location"] is { } l && loc["item"] is { } i
                && loc["player"] is { } p)
            {
                State.Scouted[l.GetValue<long>()] = [i.GetValue<long>(), p.GetValue<int>()];
            }
        }

        _dirty = true;
        NameCraftItems();
    }

    /// <summary>
    /// Each craft check's Archipelago item is named after what it sends ("Customs Access for Bob"). The names live in
    /// the locale, which the game client loads when it starts.
    /// </summary>
    private void NameCraftItems()
    {
        var texts = new Dictionary<string, string>();
        foreach (var craft in _data.Crafts)
        {
            if (craft.StandIn.Length != 24 || !State.Scouted.TryGetValue(craft.LocationId, out var held) || held.Length < 2)
            {
                continue;
            }

            var name = Sends(craft.LocationId)!;
            texts[$"{craft.StandIn} Name"] = name;
            texts[$"{craft.StandIn} ShortName"] = "AP";
            texts[$"{craft.StandIn} Description"] =
                $"{craft.Name}: the first craft of this recipe sends {name} to the multiworld. Later crafts give the " +
                "real product. You can throw this item away.";
        }

        // Contracts: what each sends, at the end of its description in the Tasks screen.
        if (Contracts.Instance?.For(ProfileId) is { } set)
        {
            foreach (var (index, key) in set.Descriptions)
            {
                if (_data.ContractLocations.TryGetValue(index, out var location) && Sends(location) is { } what)
                {
                    texts[key] = $"{key}\n\nSends to the multiworld: {what}.";
                }
            }
        }

        if (texts.Count > 0)
        {
            Contracts.Instance?.SetTexts(texts);
        }
    }

    /// <summary>The Workbench shows a craft check's Archipelago item as the product of a recipe not yet crafted.</summary>
    public string? CraftProductShown(string recipeId) =>
        CraftTarget(recipeId) is { StandIn.Length: 24 } craft ? craft.StandIn : null;

    // ------------------------------------------------------------------ the Archipelago merchant's check offers
    /// <summary>The offers this slot still sells as checks (contracts, option merchant_offers).</summary>
    public List<MerchantOfferDef> MerchantOffersForSale() =>
        Active && ContractsMode
            ? _data.MerchantOffers.Where(o => State.SlotLocations.Contains(o.LocationId) && !State.Checked.Contains(o.LocationId)
                                              && !State.MerchantOffersBought.Contains(o.Index)).ToList()
            : [];

    /// <summary>An offer's Archipelago Item was bought (and taken away again): record its check.</summary>
    public void RecordMerchantOffer(MerchantOfferDef offer)
    {
        if (State.MerchantOffersBought.Add(offer.Index))
        {
            _dirty = true;
            _merchantRefresh = true;
            Say($"Bought {offer.Name.Replace("Archipelago Merchant - ", "Archipelago offer ")}: its check goes to the multiworld.");
        }
    }

    // ------------------------------------------------------------------ The Lab: keycard caches
    /// <summary>The Labs keycard caches this slot still has to find (only on The Lab).</summary>
    public List<LabsCacheDef> LabsCachesToPlace(string? mapKey) =>
        Active && mapKey == "labs"
            ? _data.LabsCaches.Where(c => State.SlotLocations.Contains(c.LocationId) && !State.Checked.Contains(c.LocationId)
                                          && !State.LootFound.Contains(c.Tpl)).ToList()
            : [];
}
