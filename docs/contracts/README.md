# Frozen contracts, v0.1

`ContractFreezeTests` and `GddAnchorCheckTests` fail when the code or data no longer matches the `.txt` files.
`data_schemas.md` and `math_contracts.md` describe the rules in words, and where the design differs.

| File | What it locks |
|---|---|
| `public-api.txt` | Every public type and member of `LGS.Core` |
| `tuning-keys.txt` | The names of the constants in `data/tuning/balance.json`. Their values can still change |
| `gdd-anchors.txt` | The design document headings that a `gddRef` may point at (the gdd-anchor-check) |
| `rng-golden-seeds.txt` | Per line: seed, stream name, then the first eight `RandomStream.Next(1, 1000000)` rolls |

Later turns may add to the first two on purpose: run the tests once with `LGS_UPDATE_CONTRACTS=1` and
commit the result. Never regenerate the golden seeds. A change there breaks every shared seed
and saved game. They were computed with a separate SplitMix64 and FNV-1a implementation, not with this code.
