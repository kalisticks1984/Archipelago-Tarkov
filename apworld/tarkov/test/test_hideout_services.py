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
        # weapons_per_tier 1: each class has up to three steps (cheap, mid, expensive) of one gun each.
        for key, steps in merchant["lines"].items():
            if key.startswith("weapons:"):
                self.assertLessEqual(len(steps), 3, key)
                self.assertTrue(all(len(step) == 1 for step in steps), key)
        self.assertFalse(any(k.startswith("weapon:") for k in merchant["lines"]))
        self.assertLessEqual(sum(len(s) for k, s in merchant["lines"].items() if k.startswith("weapons:")), 24)
        # Ammo only for calibers a gun for sale fires.
        by_tpl = {g["tpl"]: g for g in m["guns"]}
        guns = {t for k, steps in merchant["lines"].items() if k.startswith("weapons:") for step in steps for t in step}
        calibers = {c for t in guns | {merchant["starter"]} for c in by_tpl[t]["calibers"]}
        self.assertEqual({k[len("ammo:"):] for k in merchant["lines"] if k.startswith("ammo:")},
                         {c for c in calibers if m["calibers"].get(c, {}).get("tiers")})
        # Every food step sells something to eat and something to drink.
        drinks = {f["tpl"] for f in m["food"] if f["drink"]}
        for step in merchant["lines"]["food"]:
            self.assertTrue(set(step) & drinks, "a drink")
            self.assertTrue(set(step) - drinks, "a food")
        for line in ("meds", "armor", "helmets", "carry", "food", "attachments", "keys", "stims"):
            self.assertIn(line, merchant["lines"])
        self.assertEqual([t for step in merchant["lines"]["stims"] for t in step], m["stims"])
        self.assertEqual(merchant["lines"]["meds"][0][0], m["meds"][0], "CMS first")


class TestMerchantIndividual(TarkovTestBase):
    options = {"weapon_unlocks": "individual", "weapons_per_tier": 2}

    def test_one_item_per_gun(self) -> None:
        merchant = self.world.fill_slot_data()["merchant"]
        m = load_data()["merchant"]
        singles = [k for k in merchant["lines"] if k.startswith("weapon:")]
        classes = len(m["weapon_classes"])
        self.assertGreater(len(singles), classes * 3)
        self.assertLessEqual(len(singles), classes * 3 * 2)
        pool = _pool_names(self)
        names = line_items()
        for key in singles:
            self.assertEqual(pool.count(names[key]), 1, key)


class TestWeaponsPerTier(TarkovTestBase):
    options = {"weapons_per_tier": 3}

    def test_three_per_tier(self) -> None:
        merchant = self.world.fill_slot_data()["merchant"]
        rifles = merchant["lines"]["weapons:assaultRifle"]
        self.assertEqual([len(step) for step in rifles], [3, 3, 3])
        # Each step is a price third: every gun of a step costs no more than every gun of the next.
        price = {g["tpl"]: g["price"] for g in load_data()["merchant"]["guns"]}
        for low, high in zip(rifles, rifles[1:]):
            self.assertLessEqual(max(price[t] for t in low), min(price[t] for t in high))


class TestMerchantOffers(TarkovTestBase):
    def test_ten_offers(self) -> None:
        offers = [loc for loc in self.multiworld.get_locations(self.player) if loc.name.startswith("Archipelago Merchant - Offer")]
        self.assertEqual(len(offers), 10)
        self.assertEqual(len(self.world.fill_slot_data()["merchant_offers"]), 10)
        self.assertFalse(self.can_reach_location("Archipelago Merchant - Offer 10"))
        self.collect_all_but([])
        self.assertTrue(self.can_reach_location("Archipelago Merchant - Offer 10"))


class TestNoMerchantOffers(TarkovTestBase):
    options = {"merchant_offers": 0}

    def test_none(self) -> None:
        self.assertFalse(any(loc.name.startswith("Archipelago Merchant") for loc in self.multiworld.get_locations(self.player)))
        self.assertEqual(self.world.fill_slot_data()["merchant_offers"], [])


class TestVanillaQuestsNoOffers(TarkovTestBase):
    options = {"quest_mode": "vanilla"}

    def test_offers_need_contracts(self) -> None:
        self.assertFalse(any(loc.name.startswith("Archipelago Merchant") for loc in self.multiworld.get_locations(self.player)))


class TestMerchantSmallGame(TarkovTestBase):
    """Few checks: the lines take bigger steps, but every stock item is still unlocked by the end."""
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


class TestAttachmentSteps(TarkovTestBase):
    """Every attachment step adds, per gun for sale, one optic, one mount and one grip that fit it; the second step's
    optic is a magnified scope held by that step's mount wherever the gun allows one."""

    def test_sets(self) -> None:
        merchant = self.world.fill_slot_data()["merchant"]
        m = load_data()["merchant"]
        parts = {a["tpl"]: (n, a) for n, a in enumerate(m["attachments"])}
        guns = {g["tpl"]: g for g in m["guns"]}
        sets = merchant["attachment_sets"]
        self.assertEqual(len(sets), len(merchant["lines"]["attachments"]))
        for_sale = {merchant["starter"]} | {t for k, steps in merchant["lines"].items() if k.startswith("weapons:")
                                             for step in steps for t in step}
        for step, chosen in enumerate(sets):
            self.assertEqual(sorted({t for ts in chosen.values() for t in ts}), merchant["lines"]["attachments"][step])
            for gun, tpls in chosen.items():
                self.assertIn(gun, for_sale)
                kinds = [parts[t][1]["kind"] for t in tpls]
                self.assertEqual(len(kinds), len(set(kinds)), (gun, kinds))  # at most one of each
                fits = guns[gun]["fits"]
                mounts = [parts[t][0] for t in tpls if parts[t][1]["kind"] == "mount"]
                held = {h for n in mounts for h in m["attachments"][n].get("holds", [])}
                for t in tpls:
                    n, a = parts[t]
                    self.assertTrue(n in fits[a["kind"]] or n in held, (gun, a["kind"], t))
        # Step 2: an actual scope on its mount, for every gun that can take one.
        for gun, tpls in sets[1].items():
            fits = guns[gun]["fits"]
            possible = any(m["attachments"][o].get("scope") for n in fits["mount"]
                           for o in m["attachments"][n].get("holds", []))
            if possible:
                kinds = {parts[t][1]["kind"]: parts[t] for t in tpls}
                self.assertTrue(kinds["optic"][1].get("scope"), gun)
                self.assertIn(kinds["optic"][0], m["attachments"][kinds["mount"][0]]["holds"], gun)
        # Every gun that can take all three gets all three in every step.
        for gun in for_sale:
            fits = guns[gun]["fits"]
            if fits["mount"] and fits["optic"] and fits["grip"]:
                for step in sets:
                    self.assertEqual(len(step[gun]), 3, gun)
