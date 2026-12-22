# GDD import

Generates catalog drafts directly from the v2.0 GDD. The GDD source is not committed.

```powershell
.\tools\gdd-import\Import-Gdd.ps1 -InputPath 'C:\path\to\Loot_Goblins_Stash_Complete_GDD-v2.docx'
```

The script reads the `.docx` itself (`word/document.xml`, UTF-8), so there is no manual copy/paste or hand-typed catalog.

Outputs:

- `data/items/items.json` — 108 items
- `data/floors/floors.json` — 4 floors
- `data/variants/goblins.json` — 5 playable variants
- `data/perks/perks.json` — 33 perks
- `data/denizens/denizens.json` — 10 denizens
- `artifacts/gdd-import/items-report.md`, `items-notes.md`
- `artifacts/gdd-import/perks-notes.md`, `catalogs-report.md`

`tools/gdd-import/overrides.json` carries review decisions that cannot be inferred mechanically: item tags, interaction refs, and the 14 structured curses. Its `safeLoadKg` block replaces the GDD safe loads (18/38/22/24/32 kg), which were cut by 40% so that a full sack can overload a goblin. The script exits non-zero unless all 108 items parse and the per-category counts match the GDD (`A=20, B=20, C=22, D=14, E=16, F=16`).

Known drafts to review:

- Floor 2/3 loot budgets are linearly interpolated between the GDD anchors 1,200 GP (F1) and 6,500 GP (F4).
- 23 perk effects currently fall back to `SPECIAL` drafts; `perks-notes.md` lists the original GDD text for each.
