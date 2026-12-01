"""The Archipelago merchant's stock plan (contracts mode), rolled per seed.

The merchant starts with a random pistol (with magazines and its basic ammo), an AI-2 medkit, a bandage and a splint.
Everything else is unlocked by items:
  * guns: each weapon class is split by price into three tiers (cheap, mid, expensive) and `per_tier` random guns of
    each tier are picked. In bundles, each copy of the class's unlock ("Assault Rifle Unlock") adds the next tier;
    individually, one item per picked gun. An unlocked gun comes with a magazine and its basic ammo;
  * Progressive <caliber> Ammo: the next penetration tier of that caliber (only calibers of the picked guns);
  * Progressive Medication / Armor / Helmet / Backpack / Food / Attachment / Key / Stim Stock: the next step of each.

Each line is a list of steps (lists of item templates); copy n of a line's item unlocks its first n steps. When there
are more steps than the game has room for, the longest lines are merged two steps into one until everything fits,
so everything is still for sale by the end.
"""
from __future__ import annotations

from dataclasses import dataclass, field
from typing import Dict, List

from Options import OptionError

from .data import load_data

GUN_TIERS = 3
ARMOR_PER_CLASS = 2
CARRY_STEPS = 8
FOOD_STEPS = 5
ATTACHMENT_STEPS = 4


@dataclass
class MerchantPlan:
    starter: str
    lines: Dict[str, List[List[str]]] = field(default_factory=dict)
    # Lines a tiny game has no room for: sold from the start.
    free: List[str] = field(default_factory=list)
    # Per attachment step: gun -> the optic, mount and grip that step adds for it (shown while the gun is on sale).
    attachment_sets: List[Dict[str, List[str]]] = field(default_factory=list)

    def item_count(self) -> int:
        return sum(len(steps) for steps in self.lines.values())

    def slot_data(self) -> dict:
        return {"starter": self.starter, "lines": self.lines, "free": self.free,
                "attachment_sets": self.attachment_sets}


def line_items() -> Dict[str, str]:
    """Line key -> the item that unlocks it."""
    return {i["params"]["line"]: i["name"] for i in load_data()["items"] if i["kind"] in ("unlock", "stock")}


def _chunks(values: list, count: int) -> List[list]:
    """Split into at most `count` consecutive, nearly equal steps."""
    count = max(1, min(count, len(values)))
    size, extra = divmod(len(values), count)
    out, start = [], 0
    for n in range(count):
        end = start + size + (1 if n < extra else 0)
        out.append(values[start:end])
        start = end
    return [c for c in out if c]


def pick_guns(random, guns: List[dict], starter: str, per_tier: int) -> Dict[str, List[List[str]]]:
    """Weapon class -> its tiers (cheap to expensive), each `per_tier` random guns of that price third."""
    picked: Dict[str, List[List[str]]] = {}
    for cls in load_data()["merchant"]["weapon_classes"]:
        ordered = sorted((g for g in guns if g["class"] == cls), key=lambda g: (g["price"], g["tpl"]))
        tiers = []
        for third in _chunks(ordered, GUN_TIERS):
            options = [g["tpl"] for g in third if g["tpl"] != starter]
            if options:
                tiers.append(random.sample(options, min(per_tier, len(options))))
        if tiers:
            picked[cls] = tiers
    return picked


def _attachment_steps(random, guns: List[str], steps: int) -> List[Dict[str, List[str]]]:
    """Per step, per gun: one optic, one mount and one grip that fit it (each where the gun can take one at all), from
    cheap to dear. The second step's optic is a magnified scope on a mount that holds it, where the gun allows."""
    m = load_data()["merchant"]
    parts = m["attachments"]
    by_tpl = {g["tpl"]: g for g in m["guns"]}
    sets: List[Dict[str, List[str]]] = [{} for _ in range(steps)]
    for gun in guns:
        fits = by_tpl[gun]["fits"]
        mounts = list(fits["mount"])
        held = {n: set(parts[n].get("holds", [])) for n in mounts}
        optics = sorted(set(fits["optic"]) | {o for n in mounts for o in held[n] if parts[o]["kind"] == "optic"})
        # Grips: a foregrip where the gun (or one of its mounts) takes one, else a pistol grip.
        foregrips = [g for g in fits["grip"] if parts[g].get("foregrip")]
        any_foregrip = foregrips or any(parts[g].get("foregrip") for n in mounts for g in held[n])
        direct_grips = foregrips or ([] if any_foregrip else list(fits["grip"]))
        used = set()

        def pick(pool, step):
            """A random part from this step's price quarter of the pool (indices are in price order), unused first."""
            fresh = [n for n in pool if n not in used] or list(pool)
            if not fresh:
                return None
            quarter = _chunks(sorted(fresh), steps)
            choice = random.choice(quarter[min(step, len(quarter) - 1)])
            used.add(choice)
            return choice

        for step in range(steps):
            optic = mount = None
            if step == 1:
                pairs = [(n, o) for n in mounts for o in held[n] if parts[o]["kind"] == "optic" and parts[o].get("scope")]
                if pairs:
                    mount, optic = random.choice([p for p in pairs if not {p[0], p[1]} & used] or pairs)
                    used.update((mount, optic))
                else:
                    scopes = [o for o in fits["optic"] if parts[o].get("scope")]
                    optic = pick(scopes, 0) if scopes else None
            if optic is None:
                optic = pick(optics, step)
            if mount is None and mounts:
                # A mount that holds the optic when the optic needs one, else any mount of this step's price.
                holders = [n for n in mounts if optic in held[n]]
                mount = (random.choice([n for n in holders if n not in used] or holders)
                         if holders and optic not in fits["optic"] else pick(mounts, step))
                used.add(mount)
            grip = pick(direct_grips, step) if direct_grips else None
            if grip is None and mount is not None:
                on_mount = [g for g in held.get(mount, ()) if parts[g]["kind"] == "grip"
                            and (parts[g].get("foregrip") or not any_foregrip)]
                grip = random.choice(on_mount) if on_mount else None
            if grip is None and any_foregrip and not foregrips:
                # Only a mount takes a foregrip: give the gun that mount's foregrip instead of nothing.
                holders = [(n, g) for n in mounts for g in held[n] if parts[g].get("foregrip")]
                if holders and mount is not None and optic in fits["optic"]:
                    mount, grip = random.choice(holders)
            if grip is None and fits["grip"]:
                grip = pick(fits["grip"], step)  # no foregrip possible with this optic and mount: a pistol grip
            chosen = [parts[n]["tpl"] for n in (optic, mount, grip) if n is not None]
            if chosen:
                sets[step][gun] = chosen
    return sets


def plan(random, individual_guns: bool, room: int, player_name: str, per_tier: int = 1) -> MerchantPlan:
    m = load_data()["merchant"]
    pistols = [g for g in m["guns"] if g["class"] == "pistol" and g["magazine"]]
    starter = random.choice(pistols)
    p = MerchantPlan(starter["tpl"])
    lines = p.lines

    # Guns
    picked = pick_guns(random, m["guns"], starter["tpl"], per_tier)
    for cls, tiers in picked.items():
        if individual_guns:
            for tpl in (t for tier in tiers for t in tier):
                lines[f"weapon:{tpl}"] = [[tpl]]
        else:
            lines[f"weapons:{cls}"] = tiers

    # Ammo, by caliber and penetration tier: only for calibers a gun for sale fires.
    guns_by_tpl = {g["tpl"]: g for g in m["guns"]}
    for_sale = [starter["tpl"]] + [t for tiers in picked.values() for tier in tiers for t in tier]
    calibers = {c for t in for_sale for c in guns_by_tpl[t]["calibers"]}
    for cal, info in m["calibers"].items():
        if info["tiers"] and cal in calibers:
            lines[f"ammo:{cal}"] = [list(t) for t in info["tiers"]]

    lines["meds"] = [[t] for t in m["meds"]]

    def by_class(entries):
        steps = []
        for cls in sorted({e["class"] for e in entries}):
            options = [e["tpl"] for e in entries if e["class"] == cls]
            steps += [[t] for t in random.sample(options, min(ARMOR_PER_CLASS, len(options)))]
        return steps

    lines["armor"] = by_class(m["armor"])
    lines["helmets"] = by_class(m["helmets"])
    lines["carry"] = _chunks([c["tpl"] for c in m["carry"]], CARRY_STEPS)
    # Every food step has something to eat and something to drink.
    eat = _chunks([f["tpl"] for f in m["food"] if not f.get("drink")], FOOD_STEPS)
    drink = _chunks([f["tpl"] for f in m["food"] if f.get("drink")], FOOD_STEPS)
    steps = min(len(eat), len(drink))
    lines["food"] = [eat[i] + drink[i] for i in range(steps)]
    lines["food"][-1:] = [lines["food"][-1] + sum(eat[steps:] + drink[steps:], [])] if lines["food"] else []
    # Attachments: every step adds an optic, a mount and a grip for each gun the trader can sell.
    p.attachment_sets = _attachment_steps(random, for_sale, ATTACHMENT_STEPS)
    lines["attachments"] = [sorted({t for chosen in step.values() for t in chosen}) for step in p.attachment_sets]
    keys = list(m["keys"])
    random.shuffle(keys)
    lines["keys"] = [[k] for k in keys]
    lines["stims"] = [[s] for s in m["stims"]]
    lines["headsets"] = [[h] for h in m.get("headsets", [])]

    names = line_items()
    for key in list(lines):
        if key not in names or not lines[key]:
            del lines[key]

    # Fit: merge the longest lines' steps in pairs until the items fit.
    while p.item_count() > room:
        mergeable = [k for k, steps in lines.items() if len(steps) > 1]
        if not mergeable:
            # One item per line is still too many: lines go on sale from the start, ammo first.
            spare = [k for k in lines if k.startswith("ammo:")] or [k for k in lines if not k.startswith("weapon")]
            if not spare:
                raise OptionError(
                    f"Escape from Tarkov ({player_name}): the Archipelago merchant needs {p.item_count()} gun unlock "
                    f"items but only {room} checks are free for them. Use weapon_unlocks: bundles, or add checks "
                    f"(more contracts, extracts, kill milestones or craftsanity).")
            p.free += [t for step in lines.pop(spare[0]) for t in step]
            continue
        longest = max(mergeable, key=lambda k: (len(lines[k]), k))
        steps = lines[longest]
        lines[longest] = [sum(steps[i:i + 2], []) for i in range(0, len(steps), 2)]
        if longest == "attachments":
            sets = p.attachment_sets
            p.attachment_sets = [{gun: sum((s.get(gun, []) for s in sets[i:i + 2]), [])
                                  for gun in set().union(*sets[i:i + 2])} for i in range(0, len(sets), 2)]
    return p
