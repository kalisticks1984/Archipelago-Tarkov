using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArchipelagoTarkov.Data;

/// <summary>
/// The table shared with the APWorld (tools/extract_data.py -> tarkov_data.json).
/// Embedded in the mod so item and location IDs can never disagree with the APWorld.
/// </summary>
public sealed class TarkovData
{
    [JsonPropertyName("meta")] public DataMeta Meta { get; set; } = new();
    [JsonPropertyName("maps")] public List<MapDef> Maps { get; set; } = [];
    [JsonPropertyName("traders")] public List<TraderDef> Traders { get; set; } = [];
    [JsonPropertyName("collector_quest_id")] public string CollectorQuestId { get; set; } = "";
    [JsonPropertyName("quests")] public List<QuestDef> Quests { get; set; } = [];
    [JsonPropertyName("hideout")] public List<HideoutDef> Hideout { get; set; } = [];
    [JsonPropertyName("extracts")] public List<ExtractDef> Extracts { get; set; } = [];
    [JsonPropertyName("kills")] public List<KillDef> Kills { get; set; } = [];
    [JsonPropertyName("bosses")] public List<BossDef> Bosses { get; set; } = [];
    [JsonPropertyName("loot")] public List<LootDef> Loot { get; set; } = [];
    [JsonPropertyName("crafts")] public List<CraftDef> Crafts { get; set; } = [];
    [JsonPropertyName("items")] public List<ItemDef> Items { get; set; } = [];
    [JsonPropertyName("contracts")] public List<ContractDef> Contracts { get; set; } = [];
    [JsonPropertyName("merchant")] public MerchantCatalog Merchant { get; set; } = new();
    [JsonPropertyName("labs_caches")] public List<LabsCacheDef> LabsCaches { get; set; } = [];
    [JsonPropertyName("merchant_offers")] public List<MerchantOfferDef> MerchantOffers { get; set; } = [];

    /// <summary>Archipelago contracts: contract index (0 = Kappa) -> its check.</summary>
    [JsonIgnore] public Dictionary<int, long> ContractLocations { get; private set; } = new();
    /// <summary>
    /// How far into the road to Kappa each vanilla quest is: the quests it needs (itself included) over the quests
    /// Collector needs, 0..1. Archipelago contracts unlock a quest's trader offers at that share of the line.
    /// </summary>
    [JsonIgnore] public Dictionary<string, double> QuestProgress { get; private set; } = new();

    /// <summary>Craftsanity: hideout recipe id -> its check.</summary>
    [JsonIgnore] public Dictionary<string, CraftDef> CraftsByRecipe { get; private set; } = new();

    /// <summary>Lootsanity: original item template id -> its check.</summary>
    [JsonIgnore] public Dictionary<string, LootDef> LootByTpl { get; private set; } = new();
    /// <summary>Lootsanity: stand-in ("Archipelago Item") template id -> the check it belongs to.</summary>
    [JsonIgnore] public Dictionary<string, LootDef> LootByStandIn { get; private set; } = new();
    /// <summary>Lootsanity: every loot location id.</summary>
    [JsonIgnore] public HashSet<long> LootLocationIds { get; private set; } = new();

    /// <summary>SPT bot role (bossBully, followerBigPipe...) -> boss. Case-insensitive.</summary>
    [JsonIgnore] public Dictionary<string, BossDef> BossesByRole { get; private set; } = new(StringComparer.OrdinalIgnoreCase);

    [JsonIgnore] public Dictionary<long, ItemDef> ItemsById { get; private set; } = new();
    [JsonIgnore] public Dictionary<string, long> QuestLocations { get; private set; } = new();
    [JsonIgnore] public Dictionary<(int Area, int Level), long> HideoutLocations { get; private set; } = new();
    [JsonIgnore] public Dictionary<(string Map, int Count), long> ExtractLocations { get; private set; } = new();
    [JsonIgnore] public Dictionary<long, string> LocationNames { get; private set; } = new();
    [JsonIgnore] public HashSet<long> QuestLocationIds { get; private set; } = new();
    /// <summary>lower-case SPT location id (bigmap, sandbox_high, rezervbase...) -> map key</summary>
    [JsonIgnore] public Dictionary<string, string> MapKeyByLocationId { get; private set; } = new(StringComparer.OrdinalIgnoreCase);
    [JsonIgnore] public Dictionary<string, MapDef> MapsByKey { get; private set; } = new();
    [JsonIgnore] public Dictionary<string, TraderDef> TradersByKey { get; private set; } = new();
    [JsonIgnore] public Dictionary<string, TraderDef> TradersById { get; private set; } = new();
    /// <summary>Mechanic's "Introduction", whose reward normally unlocks Jaeger.</summary>
    [JsonIgnore] public string? JaegerUnlockQuestId { get; private set; }
    /// <summary>Therapist's "Colleagues - Part 3" and Jaeger's "The Huntsman Path - Sadist" (Kappa missable).</summary>
    [JsonIgnore] public string? ColleaguesPart3Id { get; private set; }
    [JsonIgnore] public string? SadistId { get; private set; }

    public static TarkovData LoadEmbedded()
    {
        var asm = Assembly.GetExecutingAssembly();
        using var stream = asm.GetManifestResourceStream("ArchipelagoTarkov.tarkov_data.json")
                           ?? throw new InvalidOperationException("tarkov_data.json is not embedded in ArchipelagoTarkov.dll");
        var data = JsonSerializer.Deserialize<TarkovData>(stream)
                   ?? throw new InvalidOperationException("tarkov_data.json could not be read");
        data.Index();
        return data;
    }

    public void Index()
    {
        ItemsById = Items.ToDictionary(i => i.Id);
        foreach (var q in Quests)
        {
            if (q.Check && q.LocationId is { } id)
            {
                QuestLocations[q.Id] = id;
                QuestLocationIds.Add(id);
                LocationNames[id] = q.LocationName ?? q.Name;
            }
        }

        foreach (var h in Hideout)
        {
            HideoutLocations[(h.Area, h.Level)] = h.LocationId;
            LocationNames[h.LocationId] = h.Name;
        }

        foreach (var e in Extracts)
        {
            ExtractLocations[(e.Map, e.Count)] = e.LocationId;
            LocationNames[e.LocationId] = e.Name;
        }

        foreach (var k in Kills)
        {
            LocationNames[k.LocationId] = k.Name;
        }

        foreach (var b in Bosses)
        {
            BossesByRole[b.Role] = b;
            LocationNames[b.LocationId] = b.Name;
        }

        foreach (var l in Loot)
        {
            LootByTpl[l.Tpl] = l;
            LootByStandIn[l.StandIn] = l;
            LootLocationIds.Add(l.LocationId);
            LocationNames[l.LocationId] = l.Name;
        }

        // Labs keycard caches work like lootsanity items: a stand-in brought out of the raid sends the check.
        foreach (var c in LabsCaches)
        {
            c.Loot = new LootDef
            {
                Tpl = c.Tpl, Name = c.Name, Category = "labs_cache", Maps = ["labs"], StandIn = c.StandIn,
                LocationId = c.LocationId,
            };
            LootByTpl[c.Tpl] = c.Loot;
            LootByStandIn[c.StandIn] = c.Loot;
            LootLocationIds.Add(c.LocationId);
            LocationNames[c.LocationId] = c.Name;
        }

        foreach (var o in MerchantOffers)
        {
            LocationNames[o.LocationId] = o.Name;
        }

        foreach (var c in Crafts)
        {
            CraftsByRecipe[c.Recipe] = c;
            LocationNames[c.LocationId] = c.Name;
        }

        foreach (var m in Maps)
        {
            MapsByKey[m.Key] = m;
            foreach (var loc in m.LocationIds)
            {
                MapKeyByLocationId[loc] = m.Key;
            }
        }

        foreach (var t in Traders)
        {
            TradersByKey[t.Key] = t;
            TradersById[t.Id] = t;
        }

        foreach (var c in Contracts)
        {
            ContractLocations[c.Index] = c.LocationId;
            LocationNames[c.LocationId] = c.Name;
        }

        IndexQuestProgress();
        JaegerUnlockQuestId = Quests.FirstOrDefault(q => q.Name == "Introduction" && q.Trader == "mechanic")?.Id;
        ColleaguesPart3Id = Quests.FirstOrDefault(q => q.Name == "Colleagues - Part 3")?.Id;
        SadistId = Quests.FirstOrDefault(q => q.Name == "The Huntsman Path - Sadist")?.Id;
    }

    private void IndexQuestProgress()
    {
        var byId = Quests.ToDictionary(q => q.Id);
        var cache = new Dictionary<string, HashSet<string>>();

        HashSet<string> Closure(string id)
        {
            if (cache.TryGetValue(id, out var done))
            {
                return done;
            }

            var seen = new HashSet<string>();
            var stack = new Stack<string>([id]);
            while (stack.Count > 0)
            {
                var next = stack.Pop();
                if (!seen.Add(next) || !byId.TryGetValue(next, out var q))
                {
                    continue;
                }

                foreach (var p in q.Prereqs.Concat(q.FinishPrereqs))
                {
                    stack.Push(p.Id);
                }
            }

            cache[id] = seen;
            return seen;
        }

        var kappa = Math.Max(1, string.IsNullOrEmpty(CollectorQuestId) ? 254 : Closure(CollectorQuestId).Count);
        foreach (var q in Quests)
        {
            QuestProgress[q.Id] = Math.Min(1.0, Closure(q.Id).Count / (double)kappa);
        }
    }
}

public sealed class DataMeta
{
    [JsonPropertyName("spt_version")] public string SptVersion { get; set; } = "";
    [JsonPropertyName("eft_build")] public string EftBuild { get; set; } = "";
    [JsonPropertyName("item_base")] public long ItemBase { get; set; }
    [JsonPropertyName("location_base")] public long LocationBase { get; set; }
    [JsonPropertyName("data_hash")] public string DataHash { get; set; } = "";
}

public sealed class MapDef
{
    [JsonPropertyName("key")] public string Key { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("location_ids")] public List<string> LocationIds { get; set; } = [];
    [JsonPropertyName("item")] public string Item { get; set; } = "";
}

public sealed class TraderDef
{
    [JsonPropertyName("key")] public string Key { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("id")] public string Id { get; set; } = "";
}

public sealed class ContractDef
{
    [JsonPropertyName("index")] public int Index { get; set; }
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("location_id")] public long LocationId { get; set; }
}

public sealed class QuestPrereq
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
}

public sealed class QuestDef
{
    [JsonPropertyName("prereqs")] public List<QuestPrereq> Prereqs { get; set; } = [];
    [JsonPropertyName("finish_prereqs")] public List<QuestPrereq> FinishPrereqs { get; set; } = [];
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("trader")] public string? Trader { get; set; }
    [JsonPropertyName("check")] public bool Check { get; set; }
    [JsonPropertyName("location_id")] public long? LocationId { get; set; }
    [JsonPropertyName("location_name")] public string? LocationName { get; set; }
    /// <summary>For each objective, the maps it can be done on ("*" = could not be told).</summary>
    [JsonPropertyName("objective_maps")] public List<List<string>> ObjectiveMaps { get; set; } = [];
}

public sealed class HideoutDef
{
    [JsonPropertyName("area")] public int Area { get; set; }
    [JsonPropertyName("level")] public int Level { get; set; }
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("location_id")] public long LocationId { get; set; }
}

public sealed class ExtractDef
{
    [JsonPropertyName("map")] public string Map { get; set; } = "";
    [JsonPropertyName("count")] public int Count { get; set; }
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("location_id")] public long LocationId { get; set; }
}

public sealed class KillDef
{
    /// <summary>"scav" or "pmc" (see <see cref="KillTargets"/>).</summary>
    [JsonPropertyName("target")] public string Target { get; set; } = "";
    [JsonPropertyName("count")] public int Count { get; set; }
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("location_id")] public long LocationId { get; set; }
}

public sealed class BossDef
{
    [JsonPropertyName("key")] public string Key { get; set; } = "";
    [JsonPropertyName("role")] public string Role { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("maps")] public List<string> Maps { get; set; } = [];
    [JsonPropertyName("location_id")] public long LocationId { get; set; }
}

public sealed class CraftDef
{
    [JsonPropertyName("recipe")] public string Recipe { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("area")] public int Area { get; set; }
    [JsonPropertyName("level")] public int Level { get; set; }
    [JsonPropertyName("quest")] public string? Quest { get; set; }
    /// <summary>The template the recipe produces (what the first craft does not give).</summary>
    [JsonPropertyName("product")] public string Product { get; set; } = "";
    [JsonPropertyName("location_id")] public long LocationId { get; set; }
    /// <summary>The Archipelago item (named after the check) the first craft gives instead of the product.</summary>
    [JsonPropertyName("stand_in")] public string StandIn { get; set; } = "";
}

/// <summary>The Lab: an Archipelago item at a spot where one keycard color can spawn.</summary>
public sealed class LabsCacheDef
{
    [JsonPropertyName("key")] public string Key { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("keycard")] public string Keycard { get; set; } = "";
    [JsonPropertyName("tpl")] public string Tpl { get; set; } = "";
    [JsonPropertyName("stand_in")] public string StandIn { get; set; } = "";
    [JsonPropertyName("spots")] public List<double[]> Spots { get; set; } = [];
    [JsonPropertyName("location_id")] public long LocationId { get; set; }
    [JsonIgnore] public LootDef Loot { get; set; } = new();
}

/// <summary>Contracts: an Archipelago trader offer that is a check (bought for a million roubles).</summary>
public sealed class MerchantOfferDef
{
    [JsonPropertyName("index")] public int Index { get; set; }
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    /// <summary>The Archipelago Item the offer sells (taken away again when bought).</summary>
    [JsonPropertyName("stand_in")] public string StandIn { get; set; } = "";
    [JsonPropertyName("location_id")] public long LocationId { get; set; }
}

/// <summary>Contracts: what the Archipelago merchant can sell (tools/merchant_catalog.py).</summary>
public sealed class MerchantCatalog
{
    [JsonPropertyName("starter_meds")] public List<string> StarterMeds { get; set; } = [];
    [JsonPropertyName("lab_keycard")] public string LabKeycard { get; set; } = "";
    [JsonPropertyName("guns")] public List<MerchantGun> Guns { get; set; } = [];
    [JsonPropertyName("calibers")] public Dictionary<string, MerchantCaliber> Calibers { get; set; } = new();

    [JsonIgnore] private Dictionary<string, MerchantGun>? _guns;
    [JsonIgnore] public Dictionary<string, MerchantGun> GunsByTpl => _guns ??= Guns.ToDictionary(g => g.Tpl);
}

public sealed class MerchantGun
{
    [JsonPropertyName("tpl")] public string Tpl { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("class")] public string Class { get; set; } = "";
    [JsonPropertyName("calibers")] public List<string> Calibers { get; set; } = [];
    [JsonPropertyName("magazine")] public string? Magazine { get; set; }
}

public sealed class MerchantCaliber
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    /// <summary>The round an unlocked gun comes with (the caliber's lowest penetration).</summary>
    [JsonPropertyName("base")] public string Base { get; set; } = "";
}

public sealed class LootDef
{
    /// <summary>The original item template.</summary>
    [JsonPropertyName("tpl")] public string Tpl { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("category")] public string Category { get; set; } = "";
    [JsonPropertyName("maps")] public List<string> Maps { get; set; } = [];
    /// <summary>False for things bots use themselves (ammo, magazines, meds, grenades): never swapped on a bot.</summary>
    [JsonPropertyName("bot_safe")] public bool BotSafe { get; set; }
    /// <summary>The "Archipelago Item" template that stands in for it in raid.</summary>
    [JsonPropertyName("stand_in")] public string StandIn { get; set; } = "";
    [JsonPropertyName("location_id")] public long LocationId { get; set; }

    /// <summary>The item's display name (the location name without its "Loot - " prefix).</summary>
    [JsonIgnore] public string ItemName => Name.StartsWith("Loot - ", StringComparison.Ordinal) ? Name[7..] : Name;
}

/// <summary>How a raid victim counts towards the kill milestones.</summary>
public static class KillTargets
{
    public const string Scav = "scav";
    public const string Pmc = "pmc";

    /// <summary>Savage-side AI (Scavs, bosses, Raiders, Rogues, Cultists) count as Scavs, like the game's quest
    /// counters; USEC and BEAR count as PMCs.</summary>
    public static string? ForSide(string? side) => side?.ToLowerInvariant() switch
    {
        "savage" => Scav,
        "usec" or "bear" => Pmc,
        _ => null,
    };
}

public sealed class ItemDef
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("id")] public long Id { get; set; }
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("classification")] public string Classification { get; set; } = "";
    [JsonPropertyName("params")] public JsonElement Params { get; set; }

    public string? Str(string key) =>
        Params.ValueKind == JsonValueKind.Object && Params.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : null;

    public double Num(string key, double fallback = 0) =>
        Params.ValueKind == JsonValueKind.Object && Params.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number
            ? v.GetDouble()
            : fallback;
}
