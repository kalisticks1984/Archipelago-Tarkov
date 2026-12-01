from dataclasses import dataclass

from Options import Choice, DeathLink, DefaultOnToggle, OptionSet, PerGameCommonOptions, Range, Toggle


class Goal(Choice):
    """What you need to do to finish your game. With Quest Mode archipelago_contracts the goal is always the
    Kappa contract and this option is ignored.

    quest_count: complete a number of quests that are checks (see Goal Quest Count).
    collector: complete Fence's "Collector" quest (the Kappa container).
    all_extracts: survive and extract at least once from every map.
    bosses: kill every boss at least once (Reshala, Killa, Shturman, Glukhar, Sanitar, Tagilla, Kaban, Kollontay,
    Zryachiy, Partisan and the three Goons)."""
    display_name = "Goal"
    option_quest_count = 0
    option_collector = 1
    option_all_extracts = 2
    option_bosses = 3
    default = 0


class QuestMode(Choice):
    """Which quests you play.

    archipelago_contracts: Tarkov's own quests are switched off. The Archipelago trader offers a line of contracts
    written for your seed (kill, survive, boss and hand-in jobs), ordered so the items you can receive make each one
    possible. Every contract is a check and gives XP and roubles. Every other trader is locked: the Archipelago trader
    starts with a pistol (magazines and ammo), an AI-2, a bandage and a splint, and everything else it sells is
    unlocked by items: guns (see Weapon Unlocks) and Progressive stock for ammo (per caliber), meds, armor, helmets,
    backpacks, food, attachments, keys and stims. The last contract,
    "Kappa", needs every other contract done and rewards the Kappa container: finishing it is your goal, whatever
    Goal is set to.
    vanilla: Tarkov's own quests are checks (see Quest Traders and Max Quest Level) and Goal applies."""
    display_name = "Quest Mode"
    option_archipelago_contracts = 0
    option_vanilla = 1
    default = 0


class ContractCount(Range):
    """How many contracts come before the Kappa contract (Archipelago contracts only).
    The vanilla road to Kappa is 254 quests; the default is about half of that."""
    display_name = "Contract Count"
    range_start = 40
    range_end = 200
    default = 125


class GoalQuestCount(Range):
    """How many check quests must be completed for the Quest Count goal.
    If fewer quest checks exist with your other settings, the goal uses all of them."""
    display_name = "Goal Quest Count"
    range_start = 5
    range_end = 372
    default = 60


class StartingMap(Choice):
    """The map you can raid on from the start. Every other map is an item.
    Ground Zero matches the vanilla new-player experience; most early Prapor quests start there.
    The Lab is not offered because it needs a keycard to enter."""
    display_name = "Starting Map"
    option_ground_zero = 0
    option_factory = 1
    option_customs = 2
    option_woods = 3
    option_interchange = 4
    option_shoreline = 5
    option_reserve = 6
    option_lighthouse = 7
    option_streets_of_tarkov = 8
    default = 0


class StartingTraders(Choice):
    """Which traders are available from the start. Every other main trader is an item.

    prapor_and_therapist: the two traders new players lean on the most.
    random_two: two random traders out of Prapor, Therapist, Skier, Peacekeeper, Mechanic, Ragman and Jaeger.
    random_one: one random trader."""
    display_name = "Starting Traders"
    option_prapor_and_therapist = 0
    option_random_two = 1
    option_random_one = 2
    default = 0


class QuestTraders(OptionSet):
    """Traders whose quests are checks. Quests from traders left out still work as normal in game,
    they just don't send anything."""
    display_name = "Quest Traders"
    valid_keys = frozenset({"Prapor", "Therapist", "Skier", "Peacekeeper", "Mechanic", "Ragman", "Jaeger"})
    default = frozenset({"Prapor", "Therapist", "Skier", "Peacekeeper", "Mechanic", "Ragman", "Jaeger"})


class MaxQuestLevel(Range):
    """Quests that need a higher player level than this to unlock are not checks.
    Lower values make shorter games."""
    display_name = "Max Quest Level"
    range_start = 1
    range_end = 79
    default = 79








class ExtractsPerMap(Range):
    """How many successful PMC extractions on each map are checks.
    For example 2 means the first and second time you survive on Customs both send a check."""
    display_name = "Extracts Per Map"
    range_start = 0
    range_end = 5
    default = 1


class KillMilestones(Choice):
    """Checks for reaching cumulative kill totals. Kills in PMC and Scav raids both count, on unlocked maps.
    Scavs are any Scav-side AI (including bosses, Raiders and Rogues, like the game's own quest counters);
    PMCs are USEC and BEAR.

    off: no kill checks.
    short: 5 to 50 Scav kills and 1 to 25 PMC kills (8 checks).
    long: 5 to 300 Scav kills and 1 to 100 PMC kills (17 checks)."""
    display_name = "Kill Milestones"
    option_off = 0
    option_short = 1
    option_long = 2
    default = 1


SHORT_KILL_LIMITS = {"scav": 50, "pmc": 25}


class BossChecks(DefaultOnToggle):
    """Killing each boss for the first time is a check (13 checks: the Goons count as three).
    A boss is in logic once you can raid any map it spawns on; spawns are random, so some take patience."""
    display_name = "Boss Checks"




LOOT_CATEGORY_KEYS = ("barter", "keys", "medication", "provisions", "ammo", "weapons", "weapon_mods", "gear", "info",
                      "maps", "special_equipment", "money")


class Lootsanity(OptionSet):
    """Item categories whose item types are checks. The first time in a raid you find an item of a type that is
    still a check, it is an "Archipelago Item" instead (one per type per raid; the rest of that type is normal loot).
    Extract with it to send the check; you never get the original item. Dying keeps what is in your secure container,
    as usual. Leave empty to turn lootsanity off.

    Approximate number of item types (checks) per category: barter 229, keys 202, medication 42, provisions 41,
    ammo 387, weapons 162, weapon_mods 1738, gear 351, info 25, maps 6, special_equipment 11, money 3.
    Every check adds an item to the multiworld, mostly filler. The optional client plugin shows these items with the
    Archipelago symbol."""
    display_name = "Lootsanity"
    valid_keys = frozenset(LOOT_CATEGORY_KEYS)
    default = frozenset()


class LootsanityProgression(Toggle):
    """Allow loot checks to hold progression items (yours or other players').
    Off: loot checks only hold filler. Some item types are very rare spawns and the logic can't know the odds,
    so with this on a whole multiworld could wait on one unlucky spawn."""
    display_name = "Lootsanity Progression"


class Craftsanity(DefaultOnToggle):
    """The first time you finish each Workbench recipe is a check (65 with contracts, 84 with vanilla quests). That
    first craft gives an Archipelago item named after the check instead of the product; later crafts are normal.
    Your hideout is fully built when you link your profile, and every craft finishes instantly."""
    display_name = "Craftsanity"


class GearLogic(DefaultOnToggle):
    """Contracts only: the logic expects you to be equipped for a check. Boss kills and late contracts wait until the
    Archipelago trader sells class 4 armor, a gun with tier 2 ammo for it and a few meds; PMC hunts, the harder maps,
    the Lab's keycard caches and the middle of the contract line wait for class 3 armor and tier 1 ammo. The gun, ammo,
    armor and medication unlocks become progression items. Off: any check is in logic with the starter pistol."""
    display_name = "Gear Logic"


class LabsCaches(DefaultOnToggle):
    """The Lab: one Archipelago item per keycard color (Black, Green, Red, Yellow, Violet, Residential), spawned at
    one of the spots where that keycard can spawn, a new spot every raid. Extract with it to send the check (it is
    lost if you die with it outside your secure container)."""
    display_name = "Labs Keycard Caches"


class WeaponUnlocks(Choice):
    """Contracts only: how the Archipelago trader's guns are unlocked (each comes with a magazine and its basic ammo).

    bundles: one item per weapon class (Assault Rifle Unlock, SMG Unlock...); each copy adds the next few guns of
    that class.
    individual: one item per gun (AK-74U Unlock...).
    Weapons Per Tier sets how many guns there are."""
    display_name = "Weapon Unlocks"
    option_bundles = 0
    option_individual = 1
    default = 0


class WeaponsPerTier(Range):
    """Contracts only: how many guns of each weapon class the Archipelago trader can sell per tier.

    Each class (Pistol, SMG, Assault Rifle...) is split by price into three tiers: cheap, mid and expensive. This many
    random guns of each tier are picked. With bundles, each copy of a class's unlock (Assault Rifle Unlock...) adds
    the next tier; with individual, every picked gun is its own unlock. Only the calibers of picked guns get
    Progressive Ammo items. 1 is about 24 guns; 3 is about 70."""
    display_name = "Weapons Per Tier"
    range_start = 1
    range_end = 10
    default = 1


class MerchantOffers(Range):
    """Contracts only: how many offers the Archipelago trader sells as checks, for 1,000,000 roubles each. Buying
    one sends its check, which can hold any item of the multiworld. The logic expects a higher player level for each
    next offer."""
    display_name = "Merchant Offers"
    range_start = 0
    range_end = 20
    default = 10


class ShopRandomizer(Choice):
    """Randomize what the seven main traders sell. Shop items are never checks.

    vanilla: normal trader stock.
    same_category: each offer becomes a random item from the same handbook category (ammo stays ammo).
    anything: each offer becomes any item a trader sells, or a loose item such as a key, barter item or meds.
    Each offer becomes an item worth about the same as the one it replaces, so early loyalty levels stay modest.
    Prices follow the item's value; purchase limits are random, smaller for valuable items and larger at higher
    loyalty levels. The Lab keycard and Peacekeeper's/Skier's currency exchange are never changed."""
    display_name = "Shop Randomizer"
    option_vanilla = 0
    option_same_category = 1
    option_anything = 2
    default = 0


class ShopStock(Range):
    """With randomized shops: the percentage of each trader's offers that are in stock (the rest are removed).
    The Lab keycard and currency exchange are always kept."""
    display_name = "Shop Stock"
    range_start = 10
    range_end = 100
    default = 40


class ShopReshuffle(Choice):
    """When randomized shops change.

    per_seed: each trader's random stock is decided once and stays the same for the whole game.
    every_restock: new random stock every time the trader restocks."""
    display_name = "Shop Reshuffle"
    option_per_seed = 0
    option_every_restock = 1
    default = 0


class LevelPacing(Choice):
    """How the logic estimates the player level you can reach.
    Logic assumes you need more maps unlocked before high level quests and loyalty levels are expected of you.

    relaxed: one extra map is expected for every 8 player levels.
    normal: one extra map for every 10 levels.
    fast: one extra map for every 15 levels."""
    display_name = "Level Pacing"
    option_relaxed = 8
    option_normal = 10
    option_fast = 15
    default = 10


class TrapPercentage(Range):
    """Percentage of filler items replaced by traps (Fence Grudge, Exhaustion, Scav Cooldown)."""
    display_name = "Trap Percentage"
    range_start = 0
    range_end = 50
    default = 10


class StartingKit(Choice):
    """Give your PMC a random starting kit, rolled from the seed: three sets of gear (each a weapon with magazines
    and matching ammo, body armor, a helmet, a rig, a backpack, meds and food), 3 CMS, 3 Salewa and money (see
    Starting Kit Quality).

    off: the normal starting stash of your SPT profile's edition.
    extra: the kit arrives as a message on top of the normal starting stash.
    replace: your starting stash and gear are removed and the kit is all you start with (the knife, pockets and
    secure container stay). Only applies to a brand-new profile; an older profile gets the kit on top instead."""
    display_name = "Starting Kit"
    option_off = 0
    option_extra = 1
    option_replace = 2
    default = 0


class StartingKitQuality(Choice):
    """How good the random starting kit is.

    scrappy: cheap guns, light armor, little money.
    standard: mid-range guns, class 3 armor.
    geared: good guns with better ammo, class 4 armor and more money."""
    display_name = "Starting Kit Quality"
    option_scrappy = 0
    option_standard = 1
    option_geared = 2
    default = 1


class KitGraceRaids(Range):
    """With Starting Kit: replace, how many of your first PMC raids let you keep your gear when you die (the
    insurance returns nothing for those, as nothing was lost). 0 turns it off."""
    display_name = "Kit Grace Raids"
    range_start = 0
    range_end = 20
    default = 5


class Insurance(DefaultOnToggle):
    """Whether you can insure gear before a raid. The Archipelago trader is always an insurer, so the insurance
    screen works even when every other trader is locked (or another mod switched insurance off).
    Off: the insurance screen still shows, but insuring is refused."""
    display_name = "Insurance"


class InsurancePrice(Range):
    """Insurance price, in percent of the normal price (100 = normal, 50 = half, 300 = three times)."""
    display_name = "Insurance Price"
    range_start = 0
    range_end = 500
    default = 100


class PostRaidHealing(DefaultOnToggle):
    """The Archipelago trader heals you: after a raid on the treatment screen and from its Services tab, for
    roubles like Therapist. Off: healing from traders is refused (meds, the hideout and regeneration still work)."""
    display_name = "Post-Raid Healing"


class TraderBarters(Toggle):
    """Off: trades paid with items (barters) are removed, from the Archipelago trader and from every trader in
    vanilla quest mode; everything left is bought with money. On: barters stay."""
    display_name = "Trader Barters"


class TarkovDeathLink(DeathLink):
    """When your PMC dies in raid, everyone with DeathLink dies too, and the reverse.
    Receiving a death while in raid needs the optional client plugin; it is ignored outside raids."""


@dataclass
class TarkovOptions(PerGameCommonOptions):
    goal: Goal
    goal_quest_count: GoalQuestCount
    quest_mode: QuestMode
    contract_count: ContractCount
    starting_map: StartingMap
    starting_traders: StartingTraders
    quest_traders: QuestTraders
    max_quest_level: MaxQuestLevel
    extracts_per_map: ExtractsPerMap
    kill_milestones: KillMilestones
    boss_checks: BossChecks
    lootsanity: Lootsanity
    lootsanity_progression: LootsanityProgression
    craftsanity: Craftsanity
    weapon_unlocks: WeaponUnlocks
    weapons_per_tier: WeaponsPerTier
    merchant_offers: MerchantOffers
    gear_logic: GearLogic
    labs_caches: LabsCaches
    shop_randomizer: ShopRandomizer
    shop_reshuffle: ShopReshuffle
    shop_stock: ShopStock
    level_pacing: LevelPacing
    trap_percentage: TrapPercentage
    starting_kit: StartingKit
    starting_kit_quality: StartingKitQuality
    kit_grace_raids: KitGraceRaids
    insurance: Insurance
    insurance_price: InsurancePrice
    post_raid_healing: PostRaidHealing
    trader_barters: TraderBarters
    death_link: TarkovDeathLink
