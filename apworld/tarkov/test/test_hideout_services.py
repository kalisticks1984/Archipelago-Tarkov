from ..data import load_data
from ..items import STATION_ITEMS, SUPPLIES_ITEM
from ..merchant import line_items
from .bases import TarkovTestBase


def _pool_names(world_test) -> list:
    return [item.name for item in world_test.multiworld.itempool if item.player == world_test.player]


class TestNoHideoutInPool(TarkovTestBase):
    """The hideout is fully built when a profile links: no hideout checks, station items or supplies."""

    def test_nothing_hideout(self) -> None:
        pool = _pool_names(self)
        self.assertFalse(set(STATION_ITEMS.values()) & set(pool))
        self.assertNotIn(SUPPLIES_ITEM, pool)
        self.assertNotIn("Flea Market Access", pool)
        hideout_names = {h["name"] for h in load_data()["hideout"]}
        self.assertFalse(hideout_names & {loc.name for loc in self.multiworld.get_locations(self.player)})
        self.assertEqual(self.world.fill_slot_data()["hideout_levels"], "maxed")


class TestServiceOptions(TarkovTestBase):
    options = {"insurance": False, "insurance_price": 250, "post_raid_healing": False, "trader_barters": True,
               "starting_kit": "replace", "kit_grace_raids": 3}

    def test_slot_data(self) -> None:
        data = self.world.fill_slot_data()
        self.assertFalse(data["insurance"])
        self.assertEqual(data["insurance_price"], 250)
        self.assertFalse(data["post_raid_healing"])
        self.assertTrue(data["trader_barters"])
        self.assertEqual(data["kit_grace_raids"], 3)


class TestServiceDefaults(TarkovTestBase):
    def test_defaults(self) -> None:
        data = self.world.fill_slot_data()
        self.assertTrue(data["insurance"])
        self.assertEqual(data["insurance_price"], 100)
        self.assertTrue(data["post_raid_healing"])
        self.assertFalse(data["trader_barters"])
        self.assertEqual(data["kit_grace_raids"], 5)


class TestMerchantBundles(TarkovTestBase):
    """Contracts (default): no trader items; the merchant's unlocks, in weapon class bundles."""

    def test_pool_and_slot_data(self) -> None:
        pool = _pool_names(self)
        self.assertFalse({t["name"] for t in load_data()["traders"]} & set(pool), "no trader items with contracts")
        merchant = self.world.fill_slot_data()["merchant"]
        m = load_data()["merchant"]
        self.assertIn(merchant["starter"], {g["tpl"] for g in m["guns"] if g["class"] == "pistol"})
        names = line_items()
        for key, steps in merchant["lines"].items():
            self.assertEqual(pool.count(names[key]), len(steps), key)
        # Every gun but the starter is unlocked by the end.
        guns = {t for k, steps in merchant["lines"].items() if k.startswith("weapons:") for step in steps for t in step}
        self.assertEqual(guns | {merchant["starter"]}, {g["tpl"] for g in m["guns"]})
        self.assertFalse(any(k.startswith("weapon:") for k in merchant["lines"]))
        for line in ("meds", "armor", "helmets", "carry", "food", "attachments", "keys", "stims"):
            self.assertIn(line, merchant["lines"])
        self.assertEqual([t for step in merchant["lines"]["stims"] for t in step], m["stims"])
        self.assertEqual(merchant["lines"]["meds"][0][0], m["meds"][0], "CMS first")


class TestMerchantIndividual(TarkovTestBase):
    options = {"weapon_unlocks": "individual", "contract_count": 200, "extracts_per_map": 3}

    def test_one_item_per_gun(self) -> None:
        merchant = self.world.fill_slot_data()["merchant"]
        m = load_data()["merchant"]
        singles = {k for k in merchant["lines"] if k.startswith("weapon:")}
        self.assertEqual(len(singles), len(m["guns"]) - 1)
        pool = _pool_names(self)
        names = line_items()
        self.assertEqual(pool.count(names[f"weapon:{m['guns'][-1]['tpl']}"]),
                         0 if m["guns"][-1]["tpl"] == merchant["starter"] else 1)


class TestMerchantSmallGame(TarkovTestBase):
    """Few checks: the lines take bigger steps, but every gun and stock item is still unlocked by the end."""
    options = {"contract_count": 40, "kill_milestones": "off", "boss_checks": False, "craftsanity": False}

    def test_steps_merged(self) -> None:
        merchant = self.world.fill_slot_data()["merchant"]
        m = load_data()["merchant"]
        total = sum(len(steps) for steps in merchant["lines"].values())
        locations = sum(1 for loc in self.multiworld.get_locations(self.player) if loc.address is not None)
        self.assertLessEqual(total, locations)
        for line in ("meds", "keys"):
            sold = {t for step in merchant["lines"].get(line, []) for t in step} | set(merchant["free"])
            self.assertTrue(set(m[line]) <= sold, line)


class TestGearLogic(TarkovTestBase):
    """Contracts (default): boss kills wait for class 4 armor, a gun with tier 2 ammo for it and meds."""

    def test_boss_needs_gear(self) -> None:
        maps = [m["item"] for m in load_data()["maps"]]
        self.collect_by_name(maps)
        self.assertFalse(self.can_reach_location("Boss - Reshala"), "maps alone are not enough")
        self.collect_all_but([])
        self.assertTrue(self.can_reach_location("Boss - Reshala"))

    def test_gear_items_are_progression(self) -> None:
        names = line_items()
        for line in ("armor", "meds"):
            self.assertTrue(self.world.create_item(names[line]).advancement, line)
        self.assertFalse(self.world.create_item(names["food"]).advancement)

    def test_early_contracts_need_no_gear(self) -> None:
        state = self.multiworld.state
        for n in (1, 2, 3):
            self.assertTrue(self.multiworld.get_location(f"Contract {n}", self.player).can_reach(state))


class TestLabsCaches(TarkovTestBase):
    options = {"gear_logic": False}

    def test_caches_need_the_lab(self) -> None:
        caches = {c["name"] for c in load_data()["labs_caches"]}
        self.assertEqual(len(caches), 6)
        self.assertTrue(caches <= {loc.name for loc in self.multiworld.get_locations(self.player)})
        self.assertFalse(self.can_reach_location("The Lab - Black Keycard Cache"))
        self.collect_by_name([m["item"] for m in load_data()["maps"]])
        self.assertTrue(self.can_reach_location("The Lab - Black Keycard Cache"))
        self.assertTrue(self.world.fill_slot_data()["labs_caches"])
