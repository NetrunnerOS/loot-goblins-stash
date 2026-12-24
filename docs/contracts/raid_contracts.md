# Raid contract, v0.1

What stash raids promise to the rest of the game. Built in M2.4 and M2.5 from rules Vinny approved on 2026-12-23. The numbers are in
`data/tuning/balance.json` (`raid.*`, `heat.after*`, `burrow.*`, `cogs.*`) and may still change. How raids go for a test player is in the
[measurements](../balance/raid-measurements.md).

## How to use it

1. `Campaign.RaidIsDue` turns true at home at 100 Heat. `StartRun` then throws until the raid is over. Selling, breaking clockwork
   down and building upgrades still work.
2. The player prepares without a time limit. `RaidPreparation` holds the choices and keeps them possible: no more in the lockbox or the
   sack than fits, and no trap that cannot be paid. `Campaign.Forecast(RaidSetup)` says what a setup comes to.
   `Campaign.StartRaid(RaidSetup, seed)` takes the goblin, its sack, traps, bait and the lockbox. A setup that is not possible throws,
   and changes nothing. Use a fresh seed for every raid.
3. Make one `RaidPlay` from the campaign and call `Step` with small, equal steps, such as 1/30 s. `PullRope`, `SetTrap` and `Stab` go
   through it. Everything else goes through its `Goblin`, `Tricks`, `Moves` and `Supplies`, as on any floor.
4. Stop when `Result` is set. The stash, the purse, Heat and the raiders' level are then already changed and saved.

`HeadlessRaid` does steps 3 and 4 with recorded actions, like `HeadlessRun` does for trips. The game and replays use it.

`RaidPlay` also picks up a raid that was saved. `CanSet`, `AtRope`, `InTrap` and `HoldsLoot` tell a screen what is possible now. `Sprung`
lists the traps that went off. Show the player only the range of `RaidRules.WantsRange`, never `Raid.WantsGP`.

## The burrow

| Zone | What is there |
|---|---|
| `MUD_CHUTE` | The only way in and out, with trap place 0. Place 3, right at the entrance, comes with an upgrade |
| `FALSE_VAULT` | Bait, decoy chests, and trap places 1 and 2. Place 2 is in front of the hidden door |
| `TRUE_HOARD` | Behind the hidden door. The stash, the gold and the lockbox |

It is always the same, and counts as floor 0. Wall tunnels join all three zones, and the ropes of all traps hang there. Every goblin fits
in them and no hero does. Raiders cannot strike into them. They only see the hoard once the door is broken.

## What the raiders do

| Step | What happens | Time |
|---|---|---|
| `DELVE` | They walk through the chute to the False Vault | about 19 s |
| `LOOT` | They open the decoy chests, then lift bait, the most valuable first | 6 s, then as long as it takes |
| `BREAK_IN` | Only if the bait was too little: they look for the hidden door and break it. Three of them stand under trap place 2 | 8 s + 8 s |
| `LOOT` | They fill their bags in the True Hoard | 8 s |
| `EXTRACT` | They walk out the way they came | about 24 s |
| `PANIC` | At no morale, or with two fallen: they drop everything and run | |

They notice, hunt and hit the goblin as in the [hero contract](hfsm_contracts.md). What they want is rolled once for each raid, from 8 to 16% of what the
stash is worth outside the lockbox. A goblin with no health left is out for the rest of the raid, and loses nothing else.

## Morale

A squad has 100. It counts for everyone together.

| Event | Morale lost |
|---|---|
| A trap | As in the table below. Half as much again within 5 s of the last trap that caught someone |
| Something the goblin throws, lays or slams blinds, trips or holds a raider | 4 for each |
| The Hobgoblin knocks a raider out, see [his moves](hobgoblin.md#in-a-raid) | 4 |
| A raider falls | 25 |

A raider who holds bait or a bag loses half as much to traps, bombs and knock-outs. Each level above 1 makes the squad 10% harder to scare. A trap that
catches nobody is wasted, and does not start a chain. Gold teeth and hexes stop, slow or hurt raiders as anywhere else, but don't scare them.

## Traps

| Trap | Where | Its part | What it does | Morale |
|---|---|---|---|---|
| Crispy Bootleg | Chute | 079 Bat-Grease | 35 damage, and all but the Vanguard fall for 2 s | 8 each |
| Ooze Grate | Chute | 108 Ooze-Jar | 15 damage, and later traps do half as much again to them | 8 each |
| Rust & Ruin | Chute | 081 Acid | Their hits do half as much, and breaking the door takes twice as long | 8 each |
| Fool's Jackpot | Vault | The most valuable bait | 80 damage to whoever lifts it | 15 |
| Mimic Roulette | Vault | Any cursed item | At the decoy chests, 3 times in 4 Barnaby swallows a raider, who has then fallen. Once per raid | 20 |
| Rook Nest Chandelier | Vault | 044 Gold teeth | Blinds for 6 s and puts out their light for 10 s | 8 each |

- A trap costs its part, the cheapest one outside the lockbox, or 40 gold for each theme reached. A Fool's Jackpot paid with its part smashes that bait.
  Paid with gold, it does not.
- Traps with a rope catch everyone within 4 m when the goblin pulls it. The Fool's Jackpot and the Mimic Roulette go off by themselves.
- During the raid a new trap goes into an empty place after 5 s of standing still at its rope, or 3 s with oiled ropes. It is paid for at the end, so stopping early
  costs nothing. A Mimic Roulette is too late once the chests are open.

## Cogs and upgrades

Cogs only build up the burrow. They are a number (`Campaign.Cogs`), take no room, and neither raiders nor getting caught can take them.

- **Break clockwork down** at home (`Campaign.BreakDown`), for good. Its condition makes no difference: 052 Heart-Spring 10,
  055 Astral Compass 8, 015 Clockwork Chakram 6, 030 Gear-Goggles 4, 045 Pocket Sundial 3, 097 Pouch of Sprockets 3, 005 Snapped Crossbow 2.
- **Loose Cogs** lie on one floor in four, and on every second floor of the Clockwork Reliquary, 2 to 4 at a time. Walking over them is
  enough (`FloorPlay.FoundCogs`). They count at once.

`Campaign.BuyUpgrade` builds the next upgrade. The order is fixed, they stay for good, and raiders cannot break them.

| Upgrade | Cogs | What it does |
|---|---|---|
| Oiled ropes | 15 | Setting a trap during a raid takes 3 s instead of 5 |
| Bigger lockbox | 30 | 12 squares instead of 6 |
| Second chute trap | 50 | Trap place 3, at the entrance |
| Meaner traps | 75 | Every trap costs them 25% more morale |

## Practice

`Campaign.ForPractice` makes a copy of the game with raiders of any level at the door, and any number of upgrades. Nothing that happens
there reaches the real game or its save. A goblin with less than 2,000 GP of loot and gold borrows a made-up home for it
(`SampleHome.Practice`).

## The lockbox and bait

The lockbox holds 6 sack squares, or 12 with its upgrade. 150 gold take one square. Raiders never open it. Its items don't count toward what they want and
cannot pay for traps. Bait is any item from the shelves, but not gold.

## How it ends

What leaves the burrow decides.

| Ending | When | What is lost | Heat | What is won |
|---|---|---|---|---|
| `TOTAL_REPEL` | Nothing leaves | Only trap parts | 0 | One piece of gear for each fallen raider, two trips without tax, and the next raiders are one level higher, up to 5 |
| `SUCCESSFUL_CON` | Only bait leaves | The bait they took | 15 | |
| `SANCTUM_BREACH` | Hoard loot leaves | 20%, 25% or 30% of the stash outside the lockbox when up to 2, 3 or 4 raiders get out with bags, and the bait they took | 40 | |

- They take the Crown of the Vault-Warden (040) first, even if it is worth more than their share. Then they take the most valuable things that still fit, and gold for the rest.
- Gear is T2 from raiders of level 1 or 2, T3 from 3 or 4, and T4 from level 5.
- Bait and supplies that are left go back on the shelves.
- Without tax means the next two trips, and everything sold until the first taxed trip begins.
- `Campaign.RaidsSurvived` counts raids with any ending. The first one unlocks the Hobgoblin, see [unlocks](unlocks.md).

## What is guaranteed

| Subject | Promise |
|---|---|
| Nothing is lost by accident | Stash before = stash after + what the result lists + traps paid for |
| Quitting | Every event is saved, and otherwise every 5 s. A loaded raid goes on from there. It never starts over |
| Same rolls | What raiders want, Barnaby's chest and the gear depend only on the raid's seed |
| At home | No trip starts and nothing is sold while a raid is under way |
| Curses | They sleep at home. Nobody can leave the burrow |
| Broken saves | Are refused when they load |

## Where the design differs

The design column comes from [Vinny's summary](../design/design-summary.md). The game goes by the rules Vinny approved later.

| Subject | Design | Game |
|---|---|---|
| Sanctum Breach | 20 to 30% of loose gold | 20 to 30% of loot and gold |
| Data files | `data/raid/traps.json`, `data/raid/upgrades.json` | Numbers are in `balance.json` |
| Upgrades | 15/30/50/75 Cogs, without saying what they do | The same prices, for the four upgrades above |
| Hobgoblin | Unlocked for good by the first raid | The same, see [unlocks](unlocks.md) |
