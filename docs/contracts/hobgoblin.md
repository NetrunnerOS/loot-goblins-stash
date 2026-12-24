# The Hobgoblin

Built in M2.6 from rules Vinny approved on 2026-12-23. The numbers are in `data/tuning/balance.json` (`knockOut.*`, `parry.*`, `gear.*`)
and `data/variants/goblins.json`, and may still change. His own four perks (30 to 33) are not built. Vinny wants to play with him first.

## What he always had

165 health, 15 kg safe load, a 6 x 6 sack, no vents, 1.5 m more noise, a louder crouch (0.70), easier to see when he stands (1.35) and harder
when he crouches (0.75), and gold bribes that cost 35% less. He has no shiv.

## His two moves

Both are on one key. `HobgoblinMoves` (`IGoblinPlay.Moves`) holds them, for trips and raids alike. `Check` says what the key would do now,
or why it would do nothing, and changes nothing. `Strike` does it. A blow that is about to land comes before a knock-out.
Striking drops whatever he was busy with.

| | Knock-out | Parry |
|---|---|---|
| When | A hero within 2.5 m who is not hunting him, or one who is off balance | A hunter has raised a weapon, or is close enough to hit him |
| What | The hero is out for 12 s | A blow that lands within the next 0.4 s does nothing |
| Then | They wake up with a suspicion of 70 and search. Until then they notice nothing, and a Mage's light is out | The hero is off balance for 2.5 s: they can't move or hit, and he can knock them out |
| Price | A thump that is heard 4 m away, and 3 s until the next one | 20 stamina for every try, and 1.5 s until the next one. It stops one blow |
| Not on | A hero he has knocked out on this floor before, anyone who panics, and the Vanguard without the Sap-Cudgel | The Mage's bolts without a shield. The Vanguard only loses the blow, and stays on his feet |

- **Heroes raise their weapon** for 0.6 s before they hit him (`Hero.RaiseSeconds`), so that he can see the blow coming. If he is out of reach when it
  comes down, it misses. Between two hits it is still 2 s. Nothing changes for other goblins.
- **Robbing.** `PerkTricks.Steal` takes what a knocked-out hero carries, the most valuable thing first, 1 s each and without a perk. Without room
  in the sack it lands at his feet.
- **The Vanguard fetches most of a squad's loot**, so the others rarely have anything worth taking.
- In a parry with a blade in his hand, the hero also loses health. That can be the end of them.

## His two hands

`Sack` has two more places for him, `WEAPON_HAND` and `SHIELD_HAND`. Each holds one item with the `HOBGOBLIN_COMBAT` tag: shields in one, weapons in the
other. They take no room in the sack and can't fall out when it tears. They still weigh, still clink unless they are wrapped, and are lost when he is
caught. Such an item goes into an empty hand by itself when he picks it up. `HandRules.Gear` says what he can do with what he holds.

| In hand | What it does |
|---|---|
| 002 Rogue Dagger, 001 Shortsword, 011 Paired Stilettos, 009 Silvered Rapier | Every parry also cuts the hero for 10, 15, 20 or 25 health |
| 006 Sun-Mace | Knocks heroes out for 18 s |
| 107 Sap-Cudgel | Knocks heroes out for 26 s, the Vanguard too |
| 003 Oaken Buckler | Parries up to 0.6 s before the blow. Stops bolts |
| 018 Mithril Buckler | Parries up to 0.8 s before the blow, so also just before the weapon goes up. Bolts fly back and do 25 damage |

## In a raid

- A raider who is knocked out costs the squad 4 morale, like one who trips over a wire, or 2 when they hold loot. A parry costs them none.
- `Steal` on a knocked-out raider with a bag from the True Hoard puts all of it back. He takes nothing for himself.
- A raider who lies on the floor fills no bag. The others go on without them.

## What is guaranteed

| Subject | Promise |
|---|---|
| Saving | Who is out, off balance or has a weapon up, who was knocked out before, and what is in his hands. After loading he can strike again at once, and a parry under way is over |
| Older saves | Load as they were, with empty hands |
| Other goblins | Play exactly as before. `Strike` does nothing for them |

How he does for a simple test player is in the [measurements](../balance/m1-measurements.md#what-the-hobgoblins-moves-change).

## Where the design differs

The design column comes from [Vinny's summary](../design/design-summary.md), which has no numbers for the knock-out, the parry or held gear.

| Subject | Design | Game |
|---|---|---|
| Safe load | 32 kg | 15 kg, by Vinny's decision |
| Combat hand | One, whose clink counts | One for a weapon and one for a shield, and both count |
