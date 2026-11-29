"""The Archipelago merchant's stock plan (contracts mode), rolled per seed.

The merchant starts with a random pistol (with magazines and its basic ammo), an AI-2 medkit, a bandage and a splint.
Everything else is unlocked by items:
  * guns: in bundles per weapon class ("Assault Rifle Unlock" adds the next few), or one item per gun;
    an unlocked gun comes with a magazine and its basic ammo;
  * Progressive <caliber> Ammo: the next penetration tier of that caliber;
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

BUNDLE_SIZE = 3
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

    def item_count(self) -> int:
        return sum(len(steps) for steps in self.lines.values())

    def slot_data(self) -> dict:
        return {"starter": self.starter, "lines": self.lines, "free": self.free}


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


def plan(random, individual_guns: bool, room: int, player_name: str) -> MerchantPlan:
    m = load_data()["merchant"]
    pistols = [g for g in m["guns"] if g["class"] == "pistol" and g["magazine"]]
    starter = random.choice(pistols)
    p = MerchantPlan(starter["tpl"])
    lines = p.lines

    # Guns
    if individual_guns:
        for g in m["guns"]:
            if g["tpl"] != starter["tpl"]:
                lines[f"weapon:{g['tpl']}"] = [[g["tpl"]]]
    else:
        for cls in m["weapon_classes"]:
            guns = [g["tpl"] for g in m["guns"] if g["class"] == cls and g["tpl"] != starter["tpl"]]
            random.shuffle(guns)
            if guns:
                lines[f"weapons:{cls}"] = [guns[i:i + BUNDLE_SIZE] for i in range(0, len(guns), BUNDLE_SIZE)]

    # Ammo, by caliber and penetration tier
    for cal, info in m["calibers"].items():
        if info["tiers"]:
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
    lines["food"] = _chunks([f["tpl"] for f in m["food"]], FOOD_STEPS)
    lines["attachments"] = _chunks([a["tpl"] for a in m["attachments"]], ATTACHMENT_STEPS)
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
    return p
