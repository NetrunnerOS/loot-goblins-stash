# Hero contract, v0.1

What `LGS.HeroAI` and `FloorPlay` (in `LGS.Goblins`) promise to the rest of the game. The numbers are in
`data/tuning/balance.json` (`hero.*`, `floor.*`, `shiv.*`, `detection.*`) and `data/heroes/heroes.json`, and may still change.

## How to use it

Make one `FloorPlay` per floor and call `Step` with small, equal steps, such as 1/30 s. It moves the goblin and
every squad, takes hits from the goblin's health, marks the run as spotted, runs the clock and saves. `Stab`,
`Bribe` and `CallDumbwaiter` go through it too. Everything else goes through `FloorPlay.Goblin`. Stop when `Caught` is set.

## The states

A squad shares one `Activity`. A hero's own suspicion overrides it. `HeroSquad.StateOf` gives the result.

| State | What starts it | What ends it |
|---|---|---|
| `DELVE` | The start of the floor | Reaching the middle of a main room |
| `COMBAT_ENGAGED` | An ordinary monster group or ooze in that room | 30 s. The monsters are then beaten for good |
| `LOOT` | Anything lying in that room, once any fight is over | One hero has fetched the most valuable item |
| `CAMP_RECOVERY` | The camp, with anyone below 60% health | 60 s. A standing Cleric then heals everyone fully |
| `INVESTIGATE` | Suspicion of 40, a noise, or a squadmate's shout | 10 s of looking around in vain, or suspicion of 100 |
| `GOBLIN_HUNT` | Suspicion of 100, a stab, or 8 minutes on the clock | 5 s without seeing or hearing the goblin |
| `PANIC` | Two fallen heroes. The rest drop their loot | Reaching the entrance, where they leave |
| `EXTRACT` | The end of the route | Everyone is back in line. They leave with their loot |
| `BREAK_IN` | Only raiders in the goblin's burrow, see the [raid contract](raid_contracts.md) | The hidden door is broken |

## What is guaranteed

| Subject | Promise |
|---|---|
| Squad | One hero of each class, or another of the [eight squads](ways.md) that the player chose. The first squad starts in the second main room, ahead of the goblin |
| Where they go | Main rooms, side rooms and corridors. Never tunnels, dens or hidden passages, and they cannot strike into them |
| Attention | Half as fast during a fight. At the camp only one hero looks around, but all can hear. In a panic, none |
| Hits | Only a hunter who notices the goblin and has it in reach, once every 2 s |
| Cut-off | From Floor 7, a hunting Rogue who is not the closest avoids the chaser's last corridor, if the other way is at most 110 m |
| Caught | At 0 health, whatever the cause. Being seen, chased or hit is not being caught |
| Shiv | Not the Hobgoblin. 8 damage, or 16 to a hero with no suspicion. Counts as being spotted |
| Fallen heroes | Stay where they fell, with their loot beside them |
| Clock | Starts anew on each floor. At 5 minutes, or sooner by the floor's mood, a second squad, one level higher, comes in and searches every main and side room. It never leaves by itself. From 8 minutes every hero knows where the goblin is |
| Saving | Squads, their loot, monsters, traps and the clock are saved on every event, and otherwise every 5 s. A hunted goblin comes back where it was. Any other goblin comes back at the entrance |
| Same rolls | Monster hits depend only on the seed, floor, room and hit number, so loading a save never rolls one again |

Lair owners and Barnaby do not fight heroes, unless the goblin bribes the Tax-Custodian to. Bribed monsters can hold heroes
up: a held hero stands still, cannot hit and notices half as fast, and the rest of the line waits. What monsters do to the
goblin is in [monsters.md](monsters.md).

What the goblin throws can blind a hero (`Blind`), trip them (`Trip`), hold them (`Hold`) or make them stop for gold (`Bait`). A hex can make a
squad look at a body (`Lure`), slow it, or make its heroes hit each other (`Enrage`). None of it tells them where the goblin is.
`GoblinPresence.IsHiddenFrom` says from where smoke hides the goblin, which stops sight but not hearing. While `CampStinks` is set, a resting
squad waits in the corridor outside its camp, with everyone looking around, and rests on afterwards. The items are in [items.md](items.md).

The Hobgoblin can knock a hero out (`KnockOut`) and parry their hits (`GoblinPresence.Parries`). Against him, heroes raise their weapon before
they hit. See [the Hobgoblin](hobgoblin.md).

## Where the design differs

The game wins, by Vinny's decision on 2026-12-23. The design column comes from Vinny's summary.

| Subject | Design | Game |
|---|---|---|
| State names | `DELVE_PATROL`, `SUSPICIOUS_INVESTIGATE`, `GOBLIN_HUNT`, `COMBAT_ENGAGED`, `LOOT_AFTERMATH`, `CAMP_RECOVERY`, `PANIC_FRACTURE`, `FLOOR_EXTRACT` | The same eight, with shorter names, and `BREAK_IN` for raids |
| Clock | 15 minutes for a run | 5 minutes for each of its three floors |
| Overtime | Sweep-Wardens every 90 s, without end | One stronger squad, then every hero knows where the goblin is |
