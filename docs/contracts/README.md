# Frozen contracts, v0.1

`ContractFreezeTests`, `GddAnchorCheckTests`, `GoldenRunTests` and `GoldenReplayTests` fail when the code or data no longer matches the `.txt` files.
`data_schemas.md`, `math_contracts.md`, `procgen_contracts.md`, `hfsm_contracts.md`, `monsters.md`, `curses.md`, `items.md`, `perks.md`, `tricks.md`, `ways.md`, `unlocks.md`, `hobgoblin.md`,
`raid_contracts.md` and `art_manifest_contract.md` describe the rules in words, and where the design differs.

| File | What it locks |
|---|---|
| `public-api.txt` | Every public type and member of `LGS.Core` |
| `tuning-keys.txt` | The names of the constants in `data/tuning/balance.json`. Their values can still change |
| `gdd-anchors.txt` | The design document headings that a `gddRef` may point at (the gdd-anchor-check) |
| `golden-runs.txt` | A fingerprint of every floor in 16 generated runs, see `procgen_contracts.md` |
| `golden-replays.txt` | How twelve whole runs end, four of them by ways that were chosen, when `AutoPlayer` plays them. Any change to rules, numbers or dungeons shows up here |
| `rng-golden-seeds.txt` | Per line: seed, stream name, then the first eight `RandomStream.Next(1, 1000000)` rolls |

Later turns may change `public-api.txt`, `tuning-keys.txt`, `golden-runs.txt` and `golden-replays.txt` on purpose: run the tests once with `LGS_UPDATE_CONTRACTS=1` and
commit the result. Never regenerate the golden seeds. A change there breaks every shared seed
and saved game. They were computed with a separate SplitMix64 and FNV-1a implementation, not with this code.
