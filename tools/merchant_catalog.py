"""The Archipelago merchant's catalog (contracts mode), read from the SPT database.

Everything the merchant can ever sell, grouped the way its unlock items work:
  * guns (by weapon class), each with the rounds its chamber takes, its magazines and the magazine of its default
    preset;
  * rounds by caliber, in penetration tiers (the lowest tier comes with the gun, the others are Progressive Ammo);
  * meds, armor, helmets, backpacks and rigs, food and drink, attachments (optics, magazines, grips, mounts), keys
    (marked keys and TerraGroup Labs keys) and stims, each in the order its Progressive line unlocks them.

The APWorld orders and splits these into steps per seed (merchant.py); the mod sells what the received steps hold.
"""
from __future__ import annotations

import os
import re

WEAPON = "5422acb9af1c889c16000029"
AMMO = "5485a8684bdc2da71d8b4567"
MAGAZINE = "5448bc234bdc2d3c308b4569"
SIGHTS = "5448fe7a4bdc2d6f028b456b"
IRON_SIGHT = "55818ac54bdc2d5b648b456e"
FOREGRIP = "55818af64bdc2d5b648b4570"
PISTOL_GRIP = "55818a684bdc2ddd698b456d"
MOUNT = "55818b224bdc2dde698b456f"
# Magnified sights: what counts as an actual scope.
RECEIVER = "55818a304bdc2db5418b457d"
HANDGUARD = "55818a104bdc2db9688b4569"
SCOPES = ("55818add4bdc2d5b648b456f", "55818ae44bdc2dde698b456c")  # assault scope, optic scope
MEDKIT = "5448f39d4bdc2d0a728b4568"
MEDICAL = "5448f3ac4bdc2dce718b4569"
DRUGS = "5448f3a14bdc2d27728b4569"
STIMULATOR = "5448f3a64bdc2d60728b456a"
ARMOR = "5448e54d4bdc2dcc718b4568"
VEST = "5448e5284bdc2dcb718b4567"
HEADWEAR = "5a341c4086f77401f2541505"
BACKPACK = "5448e53e4bdc2d60728b4567"
FOOD = "5448e8d04bdc2ddf718b4569"
DRINK = "5448e8d64bdc2dce718b4568"
KEY = "543be5e94bdc2df1348b4568"
KEYCARD = "5c164d2286f774194c5e69fa"
HEADPHONES = "5645bcb74bdc2ded0b8b4578"

WEAPON_CLASSES = {
    "pistol": "Pistol",
    "smg": "SMG",
    "assaultRifle": "Assault Rifle",
    "assaultCarbine": "Assault Carbine",
    "marksmanRifle": "Marksman Rifle",
    "sniperRifle": "Sniper Rifle",
    "shotgun": "Shotgun",
    "machinegun": "Machine Gun",
}

AI2 = "5755356824597772cb798962"
BANDAGE = "544fb25a4bdc2dfb738b4567"
SPLINT = "544fb3364bdc2d34748b456a"
CMS = "5d02778e86f774203e7dedbe"
SURV12 = "5d02797c86f774203f38e30a"
STIMS = ["5c0e531d86f7747fa23f4d42",  # SJ6
         "5ed51652f6c34d2cc26336a1",  # M.U.L.E.
         "5c0e533786f7747fa23f4d47",  # Zagustin
         "5c0e534186f7747fa1419867"]  # eTG-c
LAB_ACCESS_KEYCARD = "5c94bbff86f7747ee735c08f"

# Penetration tier of a round (the Progressive Ammo steps): <20, <30, <40, 40+.
PEN_TIERS = (20, 30, 40)


def caliber_name(caliber: str, rounds_names: list[str]) -> str:
    """'Caliber545x39' -> '5.45x39'; falls back to the start of a round's name."""
    special = {
        "Caliber12g": "12ga", "Caliber20g": "20ga", "Caliber23x75": "23x75", "Caliber1143x23ACP": ".45 ACP",
        "Caliber762x35": ".300 Blackout", "Caliber86x70": ".338 Lapua Magnum", "Caliber366TKM": ".366 TKM",
        "Caliber9x18PM": "9x18", "Caliber9x18PMM": "9x18", "Caliber9x19PARA": "9x19", "Caliber9x21": "9x21",
        "Caliber9x33R": ".357 Magnum", "Caliber127x99": ".50 BMG", "Caliber127x33": ".50 AE",
    }
    if caliber in special:
        return special[caliber]
    m = re.fullmatch(r"Caliber(\d+)x(\d+)(R?)[A-Za-z]*", caliber)
    if m:
        bore, length, rimmed = m.groups()
        if len(bore) >= 2 and not (len(bore) == 2 and bore.startswith(("1", "2"))):
            # 545 -> 5.45, 762 -> 7.62, 127 -> 12.7, 46 -> 4.6, 57 -> 5.7
            bore = f"{bore[:2]}.{bore[2:]}" if bore.startswith("1") and len(bore) == 3 else f"{bore[0]}.{bore[1:]}"
        return f"{bore}x{length}{rimmed}"
    return rounds_names[0].split(" ")[0] if rounds_names else caliber[len("Caliber"):]


def extract_merchant(db: str, items: dict, locale: dict, globals_: dict, price_of: dict) -> dict:
    def is_a(tpl, base):
        seen = 0
        while tpl and seen < 20:
            if tpl == base:
                return True
            tpl = items.get(tpl, {}).get("_parent")
            seen += 1
        return False

    def name(tpl):
        return (locale.get(f"{tpl} Name") or items.get(tpl, {}).get("_name") or tpl).strip()

    def short(tpl):
        return (locale.get(f"{tpl} ShortName") or name(tpl)).strip()

    def buyable(tpl):
        t = items.get(tpl)
        if not t or t.get("_type") != "Item":
            return False
        p = t.get("_props", {})
        return price_of.get(tpl, 0) > 0 and not p.get("QuestItem") and not p.get("IsUnbuyable")

    presets = {}
    for preset in globals_.get("ItemPresets", {}).values():
        if preset.get("_encyclopedia"):
            presets.setdefault(preset["_encyclopedia"], preset)

    def preset_items(tpl):
        return presets.get(tpl, {}).get("_items", [])

    def armor_class(tpl):
        classes = [int(items.get(i["_tpl"], {}).get("_props", {}).get("armorClass") or 0) for i in preset_items(tpl)]
        classes.append(int(items.get(tpl, {}).get("_props", {}).get("armorClass") or 0))
        return max(classes)

    def slot_filter(props, slot_name):
        for slot in props.get("Slots", []) or []:
            if slot.get("_name") == slot_name:
                return [t for f in slot.get("_props", {}).get("filters", []) for t in f.get("Filter", [])]
        return []

    # ---------------------------------------------------------------- rounds
    rounds = {}
    for tpl, t in items.items():
        if t.get("_type") == "Item" and is_a(tpl, AMMO) and buyable(tpl):
            p = t["_props"]
            if p.get("ammoType") not in ("bullet", "buckshot"):
                continue
            rounds[tpl] = {"caliber": p.get("Caliber"), "pen": int(p.get("PenetrationPower") or 0)}

    def tier(pen):
        return sum(1 for limit in PEN_TIERS if pen >= limit)

    # ---------------------------------------------------------------- guns
    guns = []
    used_calibers = set()
    for tpl, t in items.items():
        if t.get("_type") != "Item" or not is_a(tpl, WEAPON):
            continue
        p = t["_props"]
        cls = p.get("weapClass")
        if cls not in WEAPON_CLASSES or tpl not in presets or not buyable(tpl):
            continue
        takes = {r for ch in p.get("Chambers", []) or [] for f in ch.get("_props", {}).get("filters", [])
                 for r in f.get("Filter", []) if r in rounds}
        mags = [m for m in slot_filter(p, "mod_magazine") if is_a(m, MAGAZINE) and buyable(m)]
        if not takes:
            for m in mags:
                mp = items[m]["_props"]
                takes |= {r for c in mp.get("Cartridges", []) or [] for f in c.get("_props", {}).get("filters", [])
                          for r in f.get("Filter", []) if r in rounds}
        if not takes:
            continue
        calibers = sorted({rounds[r]["caliber"] for r in takes})
        default_mag = next((i["_tpl"] for i in preset_items(tpl) if i.get("slotId") == "mod_magazine"), None)
        if p.get("ReloadMode") != "ExternalMagazine":
            mags, default_mag = [], None
        used_calibers.update(calibers)
        guns.append({"tpl": tpl, "name": short(tpl), "full_name": name(tpl), "class": cls, "calibers": calibers,
                     "magazine": default_mag if default_mag in mags else (mags[0] if mags else None),
                     "price": price_of.get(tpl, 0)})
    guns.sort(key=lambda g: (g["class"], g["price"], g["tpl"]))

    calibers = {}
    for cal in sorted(used_calibers):
        members = sorted((r for r, v in rounds.items() if v["caliber"] == cal), key=lambda r: (rounds[r]["pen"], r))
        tiers = {}
        for r in members:
            tiers.setdefault(tier(rounds[r]["pen"]), []).append(r)
        ordered = [tiers[k] for k in sorted(tiers)]
        calibers[cal] = {"name": caliber_name(cal, [name(r) for r in members]), "base": members[0],
                         "tiers": ordered[1:] if len(ordered) > 1 else []}
        if not calibers[cal]["tiers"] and len(members) > 1:
            calibers[cal]["tiers"] = [members[1:]]

    # ---------------------------------------------------------------- the other lines
    starter_meds = {AI2, BANDAGE, SPLINT}
    meds = [tpl for tpl in items if (is_a(tpl, MEDKIT) or is_a(tpl, MEDICAL) or is_a(tpl, DRUGS))
            and buyable(tpl) and tpl not in starter_meds and tpl not in (CMS, SURV12)]
    meds.sort(key=lambda t: (price_of.get(t, 0), t))
    meds = [m for m in (CMS, SURV12) if buyable(m)] + meds

    def protective(base):
        out = []
        for tpl in items:
            if is_a(tpl, base) and buyable(tpl) and tpl in presets:
                cls = armor_class(tpl)
                if cls >= 1:
                    out.append({"tpl": tpl, "class": cls, "price": price_of.get(tpl, 0)})
        return sorted(out, key=lambda a: (a["class"], a["price"], a["tpl"]))

    armor = protective(ARMOR) + [a for a in protective(VEST)]
    armor.sort(key=lambda a: (a["class"], a["price"], a["tpl"]))
    helmets = protective(HEADWEAR)

    def grid_size(tpl):
        return sum(int(g.get("_props", {}).get("cellsH", 0)) * int(g.get("_props", {}).get("cellsV", 0))
                   for g in items[tpl]["_props"].get("Grids", []) or [])

    armored_rigs = {a["tpl"] for a in armor}
    carry = [{"tpl": t, "size": grid_size(t)} for t in items
             if (is_a(t, BACKPACK) or (is_a(t, VEST) and t not in armored_rigs)) and buyable(t) and grid_size(t) > 0]
    carry.sort(key=lambda c: (c["size"], price_of.get(c["tpl"], 0), c["tpl"]))

    def restores(tpl):
        e = items[tpl]["_props"].get("effects_health") or {}
        return sum(max(0, float((e.get(k) or {}).get("value", 0))) for k in ("Energy", "Hydration"))

    food = [{"tpl": t, "restores": restores(t), "drink": is_a(t, DRINK)} for t in items
            if (is_a(t, FOOD) or is_a(t, DRINK)) and buyable(t) and restores(t) > 0]
    food.sort(key=lambda f: (f["restores"], f["tpl"]))

    def takes_any(tpl, wanted):
        return any(t in wanted for slot in items[tpl].get("_props", {}).get("Slots", []) or []
                   for f in slot.get("_props", {}).get("filters", []) for t in f.get("Filter", []))

    optic_tpls = {t for t in items if buyable(t) and is_a(t, SIGHTS) and not is_a(t, IRON_SIGHT)}
    attachments = []
    for tpl in items:
        if not buyable(tpl):
            continue
        if tpl in optic_tpls:
            kind = "optic"
        elif (is_a(tpl, RECEIVER) or is_a(tpl, HANDGUARD)) and takes_any(tpl, optic_tpls):
            kind = "mount"  # a railed dust cover or handguard: how an AK takes a sight
        elif is_a(tpl, MAGAZINE):
            kind = "magazine"
        elif is_a(tpl, FOREGRIP) or is_a(tpl, PISTOL_GRIP):
            kind = "grip"
        elif is_a(tpl, MOUNT):
            kind = "mount"
        else:
            continue
        entry = {"tpl": tpl, "kind": kind, "price": price_of.get(tpl, 0)}
        if kind == "optic":
            entry["scope"] = any(is_a(tpl, b) for b in SCOPES)
        elif kind == "grip":
            entry["foregrip"] = is_a(tpl, FOREGRIP)
        attachments.append(entry)
    attachments.sort(key=lambda a: (a["price"], a["tpl"]))

    # What fits each gun, as indices into `attachments`: mounts, optics and grips that go in a slot of the gun or of a
    # part of its default build; and for every mount, the optics and grips its own slots take.
    index = {a["tpl"]: n for n, a in enumerate(attachments)}

    def slot_takes(tpl):
        return {t for slot in items.get(tpl, {}).get("_props", {}).get("Slots", []) or []
                for f in slot.get("_props", {}).get("filters", []) for t in f.get("Filter", [])}

    for a in attachments:
        if a["kind"] == "mount":
            a["holds"] = sorted(index[t] for t in slot_takes(a["tpl"])
                                if t in index and attachments[index[t]]["kind"] in ("optic", "grip"))
    for g in guns:
        takes = set()
        for part in {g["tpl"], *(i["_tpl"] for i in preset_items(g["tpl"]))}:
            takes |= slot_takes(part)
        fits = sorted(index[t] for t in takes if t in index and attachments[index[t]]["kind"] != "magazine")
        g["fits"] = {kind: [n for n in fits if attachments[n]["kind"] == kind] for kind in ("mount", "optic", "grip")}

    headsets = [t for t in items if is_a(t, HEADPHONES) and buyable(t)]
    headsets.sort(key=lambda t: (price_of.get(t, 0), t))

    keys = [t for t in items if is_a(t, KEY) and t != LAB_ACCESS_KEYCARD and items[t].get("_type") == "Item"
            and ("marked key" in name(t).lower() or name(t).startswith("TerraGroup Labs"))]
    keys.sort(key=lambda t: (price_of.get(t, 0), t))

    return {
        "starter_meds": [AI2, BANDAGE, SPLINT],
        "lab_keycard": LAB_ACCESS_KEYCARD,
        "weapon_classes": WEAPON_CLASSES,
        "guns": guns,
        "calibers": calibers,
        "meds": meds,
        "armor": armor,
        "helmets": helmets,
        "carry": carry,
        "food": food,
        "attachments": attachments,
        "keys": keys,
        "stims": [s for s in STIMS if s in items],
        "headsets": headsets,
        "round_tiers": {r: tier(v["pen"]) for r, v in rounds.items() if v["caliber"] in used_calibers},
    }
