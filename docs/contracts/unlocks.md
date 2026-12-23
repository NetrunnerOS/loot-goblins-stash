# Unlocking goblins, and older saves

Built in M2.7, after Vinny approved the rules. How each goblin is earned is in `data/variants/goblins.json`, and the number of
tunnels in `data/tuning/balance.json` (`unlock.tunnels`).

## Who has to be earned

| Goblin | Joins |
|---|---|
| Sneak, Hoarder, Alchemist | Open from the start |
| Pry-Rat | After 15 different tunnels were crawled from one end to the other |
| Hobgoblin | After the first raid on the stash, won or lost |

- An unlocked goblin is never lost (`Campaign.Unlocked`).
- A locked goblin cannot go on a trip or defend the stash (`Campaign.IsUnlocked`). `StartRun` and `StartRaid` refuse it.
- **Nobody can be asked for something the game does not have yet.** The Hobgoblin is open to everyone while `RaidRules.ArePlayable`
  is false. Set it to true, or take it out, in the same change that puts raids on the screen (M2.5). From then on, whoever has
  not had a raid yet has to earn it. A trip that is already under way goes on.

## What counts as a crawled tunnel

- Vents and culverts count, on any floor and with any goblin. The number adds up over all trips. Hidden passages do not count:
  only about one trip in four has one, so nobody has to find one.
- The goblin has to get from one end to the other. Turning around halfway counts for nothing, and leaving the tunnel, even
  into another one, starts it over. Both directions count, but a tunnel counts once per floor.
- It counts at once (`Campaign.CrawlTunnel`), so being caught later does not undo it.
- An end is the first step of the tunnel with rock all around, because its path can begin on the floor of a room
  (`TunnelCrawl` in `LGS.Goblins`).

It takes about 4 to 6 trips, see [the measurements](../balance/m1-measurements.md#how-long-the-pry-rat-takes).

## Older saves

The file says which version it is. Version 2 came with the unlocks.

| Version | What `SaveFile` does with it |
|---|---|
| 1 | Unlocks the Pry-Rat and the Hobgoblin, because everyone could play them. All else stays as it was, also a trip under way |
| 2 | The current one |
| Newer | Refuses it and leaves the file alone |

Opening an older save copies the file to `<name>-version-1.save` first, and then saves the converted game.

To change what a save holds:

1. Does a default suit older saves? Then add the field to `CampaignState` with that default and check it in `Campaign`
   (`Validate`). Nothing else is needed.
2. If not, raise `SaveFile.Version` and add a step to `SaveFile.Upgrade`. Steps work on the file's own text and never use the
   catalog or the rules, so that they still do the same years later. Never change an old step.
3. Keep a save of the old version for the tests, like `tests/LGS.Core.Tests/version-1.save`. The game wrote it before unlocks
   existed. Don't make it again.

## Starting over

**New game** on the home screen (`SaveFile.StartOver`) renames the save and its backup to `game-old.save`, or `game-old-2.save`
and so on, and starts from nothing. No game is deleted. [game/README.md](../../game/README.md#saves-and-recordings) says how to go back.

## Where the design differs

The design column comes from Vinny's goblin data and [Vinny's summary](../design/design-summary.md).

| Subject | Design | Game |
|---|---|---|
| Pry-Rat | "Shortcut exploration milestones", without a number | 15 different tunnels |
| Hobgoblin | Survive the first raid | The same. Every raid is survived, also a lost one |
