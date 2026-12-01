# Escape from Tarkov (SPT)

## Where is the options page?

The [player options page for this game](../player-options) contains all the options you need to configure and export a
config file.

## What version of the game does this use?

This world is played on **SPT 4.1.6** (Single Player Tarkov), which runs on the Escape from Tarkov client build
**0.16.9.5.40743**. It does not work with the official PvE or PvP modes.

## What does randomization do to this game?

- **Maps are locked.** You start with one map (Ground Zero by default). Every other map, including The Lab, is an
  item called `<Map> Access`. Locked maps are hidden from the map selection screen, and transit points that lead to
  a locked map are switched off.
- **Traders are locked.** With vanilla quests, Prapor, Therapist, Skier, Peacekeeper, Mechanic, Ragman and Jaeger
  are items; you start with two of them (Prapor and Therapist by default). With contracts, only the Archipelago
  trader is open.
- **The Flea Market is always closed.**
- **The hideout is fully built** when you link your profile, and every craft is instant.
- **Quests are Archipelago contracts** (by default). Tarkov's own quests are switched off; the Archipelago trader
  offers a line of contracts written for your seed, ending with the Kappa contract. With `quest_mode: vanilla` you play
  Tarkov's own quests instead.
- **With contracts, the Archipelago trader is the only trader.** It starts with a pistol (magazines and ammo), an
  AI-2, a bandage and a splint. Guns (a few per weapon class and price tier, in class bundles or one per gun) and
  Progressive stock for ammo per caliber, meds, armor, helmets, backpacks, food, attachments, keys, stims and headsets
  are items. It also sells Archipelago checks for 1,000,000 roubles each (`merchant_offers`).
- Everything else about Tarkov stays the same: loot and AI.

## What is a check?

- Completing an Archipelago contract (125 by default, set with `contract_count`, plus the Kappa contract). Contracts
  ask you to kill Scavs, PMCs or a boss, survive a map, or hand over found-in-raid items, and pay XP, roubles and
  standing with a main trader. Several are open at once, in an order your items make possible.
- With `quest_mode: vanilla`: completing a quest from one of the seven main traders. Quests that can't be completed
  reliably (seasonal events, faction-only quests, branching quests where completing one fails another) are not
  checks.
- Surviving and extracting from a map, a number of times per map (optional).
- Reaching a total number of Scav or PMC kills (optional). Kills in PMC and Scav raids both count, on unlocked maps.
- Killing each boss for the first time (optional): Reshala, Killa, Shturman, Glukhar, Sanitar, Tagilla, Kaban,
  Kollontay, Zryachiy, Partisan, and each of the Goons (Knight, Big Pipe, Birdeye).
- Lootsanity (optional): bringing out an item type for the first time, for the categories you choose. In each raid the
  first spawn of an unchecked type is an *Archipelago Item*; extract with it (or keep it in your secure container if
  you die) to send the check. You don't get the original item.
- Craftsanity (on by default): the first craft of each Workbench recipe. That first craft gives an Archipelago item
  named after the check instead of its product.
- With contracts: buying one of the Archipelago trader's offers (10 by default, `merchant_offers`) for 1,000,000
  roubles.

Traders' shops can also be randomized (`shop_randomizer`); apart from those offers, what you buy is never a check.

## What items can I receive?

Besides map unlocks you can receive, with contracts, the Archipelago trader's gun unlocks and Progressive stock, and
with vanilla quests, traders; and experience, trader reputation, money, and crates of
weapons, armor, medicine, ammo, keys, stimulants, barter goods and provisions. Physical items arrive in your
**System** messages in the in-game messenger; open the message and press "Receive" to collect them. The **Archipelago**
contact tells you what you received.

Traps: *Fence Grudge* (lowers Fence reputation), *Exhaustion* (drains energy and hydration) and *Scav Cooldown*
(adds 20 minutes to your Scav cooldown).

## Can I start with something different?

Yes: `starting_kit` gives you a random kit rolled from the seed (a weapon with matching ammo and magazines, armor,
a rig, a backpack, meds, food and money), either on top of your normal starting stash or instead of it.
`starting_kit_quality` picks how good it is.

## What is the goal?

With Archipelago contracts: finish the Kappa contract. It is offered once every other contract is done and rewards
the Kappa container.

With vanilla quests, one of:
- complete a set number of quests that are checks,
- complete Fence's *Collector* quest (Kappa),
- extract at least once from every map,
- kill every boss at least once.

For the Collector goal, take Therapist's *Colleagues - Part 3* before turning in Jaeger's *The Huntsman Path - Sadist*:
it is only offered while Sadist is in progress. The mod reminds you in game.

## What does another world's item look like in Tarkov?

When you complete a check, the Archipelago contact tells you which item you sent and to whom.
