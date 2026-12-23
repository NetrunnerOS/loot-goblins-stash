[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$InputPath,

    [string]$OutDir = 'data',
    [string]$ReportDir = 'artifacts/gdd-import'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$invariant = [System.Globalization.CultureInfo]::InvariantCulture
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

$overridesPath = Join-Path $PSScriptRoot 'overrides.json'
$overrides = @{}
$safeLoadOverrides = @{}
$curseOverrides = @{}
if (Test-Path $overridesPath) {
    $overrideJson = [System.IO.File]::ReadAllText($overridesPath, [System.Text.Encoding]::UTF8) | ConvertFrom-Json
    $itemsProperty = $overrideJson.PSObject.Properties['items']
    if ($null -ne $itemsProperty) {
        foreach ($property in $itemsProperty.Value.PSObject.Properties) {
            $overrides[$property.Name] = $property.Value
        }
    }
    $safeLoadProperty = $overrideJson.PSObject.Properties['safeLoadKg']
    if ($null -ne $safeLoadProperty) {
        foreach ($property in $safeLoadProperty.Value.PSObject.Properties) {
            $safeLoadOverrides[$property.Name] = [double]$property.Value
        }
    }
    $cursesProperty = $overrideJson.PSObject.Properties['curses']
    if ($null -ne $cursesProperty) {
        foreach ($property in $cursesProperty.Value.PSObject.Properties) {
            $curseOverrides[$property.Name] = $property.Value
        }
    }
}
$overrideCount = 0
$curseCount = 0

function Get-GddText {
    param([string]$Path)

    if ([System.IO.Path]::GetExtension($Path) -eq '.docx') {
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $temp = Join-Path ([System.IO.Path]::GetTempPath()) ("gdd-" + [guid]::NewGuid().ToString('N'))
        [System.IO.Compression.ZipFile]::ExtractToDirectory($Path, $temp)
        try {
            $documentPath = Join-Path $temp 'word\document.xml'
            $xml = [System.IO.File]::ReadAllText($documentPath, [System.Text.Encoding]::UTF8)
        }
        finally {
            Remove-Item $temp -Recurse -Force
        }

        $xml = $xml -replace '</w:p>', "`n"
        $xml = $xml -replace '<w:br[^>]*/>', "`n"
        $xml = $xml -replace '<w:tab[^>]*/>', "`t"
        $xml = $xml -replace '</w:tc>', ' | '
        $xml = $xml -replace '</w:tr>', "`n"
        $text = [System.Text.RegularExpressions.Regex]::Replace($xml, '<[^>]+>', '')
        return [System.Net.WebUtility]::HtmlDecode($text)
    }

    return [System.IO.File]::ReadAllText($Path, [System.Text.Encoding]::UTF8)
}

function ConvertTo-Double {
    param([string]$Text, [string]$Path)
    $value = 0.0
    if (-not [double]::TryParse($Text, [System.Globalization.NumberStyles]::Float, $invariant, [ref]$value)) {
        throw "$Path : cannot parse '$Text' as a number."
    }
    return $value
}

function ConvertTo-Int {
    param([string]$Text, [string]$Path)
    $value = 0
    if (-not [int]::TryParse($Text, [System.Globalization.NumberStyles]::Integer, $invariant, [ref]$value)) {
        throw "$Path : cannot parse '$Text' as an integer."
    }
    return $value
}

function Split-CellList {
    param([string]$Text)
    return @($Text -split '[,;]' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
}

function Get-GddBlocks {
    param(
        [string[]]$Lines,
        [string]$StartPattern,
        [string]$EndPattern
    )

    $blocks = New-Object 'System.Collections.Generic.List[object]'
    $inSection = $false
    $current = $null

    foreach ($raw in $Lines) {
        $line = $raw.TrimEnd()

        if (-not $inSection) {
            if ($line -match $StartPattern) { $inSection = $true }
            continue
        }

        if ($line -match $EndPattern) { break }

        if ($line -match '^\s*\|') {
            if ($null -ne $current) {
                $cellText = $line -replace '^\s*\|', ''
                foreach ($piece in ($cellText -split '\s*\|\s*')) {
                    $current.Cells.Add($piece.Trim())
                }
            }
            continue
        }

        if (-not [string]::IsNullOrWhiteSpace($line)) {
            if ($null -ne $current) {
                while ($current.Cells.Count -gt 0 -and [string]::IsNullOrWhiteSpace($current.Cells[$current.Cells.Count - 1])) {
                    $current.Cells.RemoveAt($current.Cells.Count - 1)
                }
                $blocks.Add($current)
            }
            $current = [pscustomobject]@{
                Label = $line.Trim()
                Cells = (New-Object 'System.Collections.Generic.List[string]')
            }
        }
    }

    if ($null -ne $current) {
        while ($current.Cells.Count -gt 0 -and [string]::IsNullOrWhiteSpace($current.Cells[$current.Cells.Count - 1])) {
            $current.Cells.RemoveAt($current.Cells.Count - 1)
        }
        $blocks.Add($current)
    }

    return $blocks
}

$text = Get-GddText -Path $InputPath
$lines = $text -split "`r?`n"

$items = New-Object 'System.Collections.Generic.List[object]'
$notes = New-Object 'System.Collections.Generic.List[object]'
$failures = New-Object 'System.Collections.Generic.List[string]'
$category = $null
$seenIds = New-Object 'System.Collections.Generic.HashSet[string]'

for ($i = 0; $i -lt $lines.Count; $i++) {
    $line = $lines[$i].TrimEnd()

    if ($line -match '^Category ([A-F]):') {
        $category = $Matches[1]
        continue
    }

    if ($items.Count -gt 0 -and $line -match '^8\. Goblin Perk Compendium') {
        break
    }

    if (-not $category -or $line -notmatch '^(\d{3})\s*$') {
        continue
    }

    $id = $Matches[1]
    $idNumber = [int]$id
    if ($idNumber -lt 1 -or $idNumber -gt 108) {
        continue
    }
    if (-not $seenIds.Add($id)) {
        $failures.Add("$id : duplicate item id.")
        continue
    }

    $cells = New-Object 'System.Collections.Generic.List[string]'
    $j = $i + 1
    while ($j -lt $lines.Count -and $lines[$j] -match '^\s*\|') {
        $cells.Add(($lines[$j] -replace '^\s*\|\s?', '').Trim())
        $j++
    }
    $i = $j - 1

    while ($cells.Count -gt 0 -and [string]::IsNullOrWhiteSpace($cells[$cells.Count - 1])) {
        $cells.RemoveAt($cells.Count - 1)
    }

    if ($cells.Count -lt 7) {
        $failures.Add("$id : expected 7 cells, got $($cells.Count).")
        continue
    }

    $name = $cells[0]
    $tierRaw = $cells[1]
    $gridRaw = $cells[2]
    $weightRaw = $cells[3]
    $gpRaw = $cells[4]
    $clinkRaw = $cells[5]
    $note = $cells[6]

    $tier = $null
    if ($tierRaw -match '^T[1-4]$') { $tier = $tierRaw.ToUpperInvariant() }
    elseif ($tierRaw -match '^Cursed$') { $tier = 'CURSED' }
    elseif ($tierRaw -match '^Util$') { $tier = 'UTIL' }
    else { $failures.Add("$id : unknown tier '$tierRaw'."); continue }

    if ($gridRaw -notmatch '^(\d+)\s*[\u00D7x]\s*(\d+)$') {
        $failures.Add("$id : cannot parse grid '$gridRaw'.")
        continue
    }
    $width = [int]$Matches[1]
    $height = [int]$Matches[2]

    try {
        $weight = ConvertTo-Double -Text $weightRaw -Path "$id.weightKg"
        $baseGp = ConvertTo-Int -Text $gpRaw -Path "$id.baseGP"
    }
    catch {
        $failures.Add($_.Exception.Message)
        continue
    }

    if ($clinkRaw -notmatch '^(\d)') {
        $failures.Add("$id : cannot parse clink '$clinkRaw'.")
        continue
    }
    $clink = [int]$Matches[1]

    $tags = New-Object 'System.Collections.Generic.List[string]'
    if ($clinkRaw -match 'Pad') {
        if ($clink -ne 0) {
            $failures.Add("$id : PAD annotation with non-zero clink '$clinkRaw'.")
            continue
        }
        $tags.Add('PAD')
    }
    if ($note -match 'Royal Tag') { $tags.Add('ROYAL') }
    if ($note -match 'Sharp') { $tags.Add('SHARP') }
    if ($category -eq 'D') { $tags.Add('CURSED') }
    if ($note -match 'Holy') { $tags.Add('HOLY') }

    $override = $null
    if ($overrides.ContainsKey($id)) {
        $override = $overrides[$id]
        $overrideCount++
        $tagsProperty = $override.PSObject.Properties['tags']
        if ($null -ne $tagsProperty) {
            foreach ($extraTag in @($tagsProperty.Value)) {
                $tagText = [string]$extraTag
                if (-not $tags.Contains($tagText)) { $tags.Add($tagText) }
            }
        }
    }

    $item = [ordered]@{
        id          = $id
        displayId   = "#$id"
        name        = $name
        category    = $category
        tier        = $tier
        footprint   = [ordered]@{ width = $width; height = $height }
        rotatable   = $true
        weightKg    = $weight
        baseGP      = $baseGp
        clink       = $clink
        tags        = @($tags.ToArray())
        condition   = [ordered]@{
            default     = 'INTACT'
            shattered   = 0.45
            battleWorn  = 0.75
            intact      = 1.0
            masterwork  = 1.35
        }
        artKey      = "item.icon.$id"
    }

    if ($note -match '\+10% seam-tear') { $item.sharpBorderPenalty = 0.10 }
    elseif ($note -match '\+15% seam-tear') { $item.sharpBorderPenalty = 0.15 }

    if ($tags.Contains('ROYAL')) { $item.royalHeat = 12 }

    if ($note -match 'Strip time:\s*([\d.]+)\s*s') {
        $item.stripSeconds = ConvertTo-Double -Text $Matches[1] -Path "$id.stripSeconds"
    }

    switch ($id) {
        '041' { $item.stack = [ordered]@{ maxUnits = 150; unit = 'GOLD'; goldPerCell = 150 } }
        '043' { $item.stack = [ordered]@{ maxUnits = 5; unit = 'COUNT' } }
    }

    if ($null -ne $override) {
        $rotatableProperty = $override.PSObject.Properties['rotatable']
        if ($null -ne $rotatableProperty) { $item.rotatable = [bool]$rotatableProperty.Value }

        $cogsProperty = $override.PSObject.Properties['cogs']
        if ($null -ne $cogsProperty) { $item['cogs'] = [int]$cogsProperty.Value }

        $specialRefsProperty = $override.PSObject.Properties['specialRefs']
        if ($null -ne $specialRefsProperty) { $item['specialRefs'] = @($specialRefsProperty.Value) }
    }

    if ($curseOverrides.ContainsKey($id)) {
        $item['curse'] = $curseOverrides[$id]
        $curseCount++
    }

    $items.Add($item)
    $notes.Add([ordered]@{ id = $id; name = $name; note = $note })
}

$itemsPath = Join-Path (Join-Path $OutDir 'items') 'items.json'
$reportPath = Join-Path $ReportDir 'items-report.md'
$notesPath = Join-Path $ReportDir 'items-notes.md'

New-Item -ItemType Directory -Force -Path (Split-Path $itemsPath) | Out-Null
New-Item -ItemType Directory -Force -Path $ReportDir | Out-Null

$sorted = @($items | Sort-Object { $_['id'] })
$json = ConvertTo-Json -InputObject $sorted -Depth 20
[System.IO.File]::WriteAllText($itemsPath, $json + [Environment]::NewLine, $utf8NoBom)

$floorBlocks = Get-GddBlocks -Lines $lines -StartPattern '^3\. Dungeon Structure & Exploration\s*$' -EndPattern '^4\. Mob Interactions, Specialist Rooms & Factions \(Expanded\)\s*$'
$floors = New-Object 'System.Collections.Generic.List[object]'
$floorIds = @('F1_SUNKEN_CISTERN', 'F2_CLOCKWORK_RELIQUARY', 'F3_ASHFALL_OSSUARY', 'F4_SOVEREIGNS_VAULT')

foreach ($block in $floorBlocks) {
    if ($block.Label -notmatch '^(\d)\.\s+(.+)$') { continue }
    $index = [int]$Matches[1]
    if ($index -lt 1 -or $index -gt 4 -or $block.Cells.Count -lt 3) { continue }

    $name = $Matches[2].Trim()
    $lairText = ($block.Cells -join ' ')
    $lairs = New-Object 'System.Collections.Generic.List[string]'
    if ($lairText -match 'Silk-Vault') { $lairs.Add('SILK_VAULT_CAVERN') }
    if ($lairText -match 'Murk') { $lairs.Add('MURK_CANAL') }
    if ($lairText -match 'Hex-Weaver') { $lairs.Add('HEX_WEAVER_SHRINE') }
    if ($lairText -match 'Carrion Rook') { $lairs.Add('CARRION_RAFTERS') }
    if ($lairText -match 'Tax-Custodian|Grand Hall') { $lairs.Add('GRAND_HALL') }
    if ($lairText -match 'sluice') { $lairs.Add('SUMP_SLUICE_BASIN') }
    if ($index -eq 4) { $lairs.Add('HIGH_SECURITY_VAULT') }
    # Not in the GDD floor text: homes for Vespera on Floor 2 and the Carrion Rooks on Floor 3.
    if ($index -eq 2) { $lairs.Add('SILK_VAULT_CAVERN') }
    if ($index -eq 3) { $lairs.Add('CARRION_RAFTERS') }
    if ($lairs.Count -eq 0) { $lairs.Add('SKIRMISH') }

    $floors.Add([ordered]@{
        id              = $floorIds[$index - 1]
        index           = $index
        name            = $name
        theme           = $block.Cells[0]
        lootBudgetGP    = @(532, 1315, 2098, 2882)[$index - 1]
        minRooms        = @(5, 6, 7, 8)[$index - 1]
        maxRooms        = @(7, 8, 9, 10)[$index - 1]
        heroLevels      = @(@(1, 1, 1), @(2, 2, 2), @(3, 3, 3), @(4, 4, 5))[$index - 1]
        roomShapes      = @(
            [ordered]@{ RECTANGLE = 2; L_SHAPE = 1; ROUND = 3; COLLAPSED = 3; PILLARS = 1 },
            [ordered]@{ RECTANGLE = 2; L_SHAPE = 2; ROUND = 3; COLLAPSED = 0; PILLARS = 3 },
            [ordered]@{ RECTANGLE = 1; L_SHAPE = 3; ROUND = 1; COLLAPSED = 4; PILLARS = 1 },
            [ordered]@{ RECTANGLE = 2; L_SHAPE = 2; ROUND = 2; COLLAPSED = 0; PILLARS = 4 }
        )[$index - 1]
        hazards         = @(Split-CellList $block.Cells[1])
        specialistLairs = @($lairs | Select-Object -Unique)
        lootBias        = @(Split-CellList $block.Cells[2])
        favouredItems   = @(
            @('001', '002', '004', '023', '041', '043', '044', '077', '078', '079', '085', '091'),
            @('015', '030', '045', '046', '047', '048', '052', '053', '054', '055', '057', '058', '059', '062', '097', '098'),
            @('006', '025', '042', '049', '053', '056', '058', '063', '064', '065', '066', '067', '068', '069', '070', '071', '072', '073', '074', '075', '076', '084'),
            @('017', '018', '019', '020', '032', '038', '039', '040', '046', '048', '049', '050', '051', '058', '060', '061', '062', '076')
        )[$index - 1]
    })
}

$floorsPath = Join-Path (Join-Path $OutDir 'floors') 'floors.json'
New-Item -ItemType Directory -Force -Path (Split-Path $floorsPath) | Out-Null
[System.IO.File]::WriteAllText($floorsPath, (ConvertTo-Json -InputObject $floors.ToArray() -Depth 20) + [Environment]::NewLine, $utf8NoBom)

$variantBlocks = Get-GddBlocks -Lines $lines -StartPattern '^5\. Character Variety \(Playable Goblin Roster . Expanded\)\s*$' -EndPattern '^6\. Loot Economy, Encumbrance & Acoustic Math\s*$'
$variants = New-Object 'System.Collections.Generic.List[object]'
$variantDisplayNames = @{ 'SNEAK' = 'Sneak'; 'HOARDER' = 'Hoarder'; 'ALCHEMIST' = 'Alchemist Goblin'; 'PRY_RAT' = 'Pry-Rat'; 'HOBGOBLIN' = 'Hobgoblin' }
$variantMeta = @{
    'SNEAK'     = @{ Crouch = 0.45; VisCrouch = 0.40; VisStand = 1.00; Innate = 1;  Unlock = 'START';         UnlockText = 'Starter variant.';                           Stamina = 1.0 }
    'HOARDER'   = @{ Crouch = 0.45; VisCrouch = 0.40; VisStand = 1.00; Innate = 7;  Unlock = 'START';         UnlockText = 'Starter variant.';                           Stamina = 1.0 }
    'ALCHEMIST' = @{ Crouch = 0.45; VisCrouch = 0.40; VisStand = 1.00; Innate = 13; Unlock = 'START';         UnlockText = 'Starter variant.';                           Stamina = 1.0 }
    'PRY_RAT'   = @{ Crouch = 0.45; VisCrouch = 0.40; VisStand = 1.00; Innate = 19; Unlock = 'MILESTONE';     UnlockText = 'Unlocked via shortcut exploration milestones.'; Stamina = 1.25 }
    'HOBGOBLIN' = @{ Crouch = 0.70; VisCrouch = 0.75; VisStand = 1.35; Innate = 29; Unlock = 'RAID_SURVIVAL'; UnlockText = 'Survive your first Stash Defense Raid.';       Stamina = 1.0 }
}

foreach ($block in $variantBlocks) {
    if ($block.Label -notmatch '^(Sneak|Hoarder|Alchemist Goblin|Pry-Rat|Hobgoblin)(\s*\(.*\))?$') { continue }
    if ($block.Cells.Count -lt 5) { continue }

    $id = if ($block.Label -match '^Sneak') { 'SNEAK' }
          elseif ($block.Label -match '^Hoarder') { 'HOARDER' }
          elseif ($block.Label -match '^Alchemist') { 'ALCHEMIST' }
          elseif ($block.Label -match '^Pry-Rat') { 'PRY_RAT' }
          else { 'HOBGOBLIN' }

    if ($block.Cells[0] -notmatch '([\d.]+)\s*kg') {
        $failures.Add("$id : cannot parse safe load.")
        continue
    }
    $safeLoad = ConvertTo-Double -Text $Matches[1] -Path "$id.safeLoadKg"
    if ($safeLoadOverrides.ContainsKey($id)) { $safeLoad = $safeLoadOverrides[$id] }

    if ($block.Cells[1] -notmatch '(\d+)\s*HP') {
        $failures.Add("$id : cannot parse HP.")
        continue
    }
    $hp = [int]$Matches[1]

    $profile = $block.Cells[3]
    $gridDefaults = @{ 'SNEAK' = @(5, 4); 'ALCHEMIST' = @(6, 4); 'PRY_RAT' = @(6, 4) }
    if ($profile -match '(\d+)\s*[\u00D7x]\s*(\d+)\s*(?:sack grid|Tactical Rig)') {
        $sackWidth = [int]$Matches[1]; $sackHeight = [int]$Matches[2]
    } else {
        $sackWidth = $gridDefaults[$id][0]; $sackHeight = $gridDefaults[$id][1]
    }

    $reagentSlots = 0
    if ($profile -match '(\d+)\s+dedicated\s+1[\u00D7x]1\s+Zero-Clink') { $reagentSlots = [int]$Matches[1] }

    $meta = $variantMeta[$id]
    $variants.Add([ordered]@{
        id                  = $id
        displayName         = $variantDisplayNames[$id]
        hpMax               = $hp
        safeLoadKg          = $safeLoad
        sackGrid            = [ordered]@{ width = $sackWidth; height = $sackHeight }
        secretPocket        = [ordered]@{ width = 2; height = 1 }
        reagentSlots        = $reagentSlots
        stance              = [ordered]@{ crouchNoiseMult = $meta.Crouch; visibilityCrouch = $meta.VisCrouch; visibilityStand = $meta.VisStand; visibilityLimp = 1.60 }
        baseNoiseBonusM     = if ($id -eq 'HOBGOBLIN') { 1.5 } else { 0 }
        ventilation         = [ordered]@{ oneTileVents = ($id -ne 'HOBGOBLIN'); twoTileCulverts = $true }
        bribeCostMultiplier = if ($id -eq 'HOBGOBLIN') { 0.65 } else { 1.0 }
        staminaRegenMult    = $meta.Stamina
        innatePerkId        = $meta.Innate
        unlock              = [ordered]@{ kind = $meta.Unlock; description = $meta.UnlockText }
    })
}

$variantsPath = Join-Path (Join-Path $OutDir 'variants') 'goblins.json'
New-Item -ItemType Directory -Force -Path (Split-Path $variantsPath) | Out-Null
[System.IO.File]::WriteAllText($variantsPath, (ConvertTo-Json -InputObject $variants.ToArray() -Depth 20) + [Environment]::NewLine, $utf8NoBom)

$perkBlocks = Get-GddBlocks -Lines $lines -StartPattern '^8\. Goblin Perk Compendium \(33 Unique Perks\)\s*$' -EndPattern '^9\. Procedural Level Generation \(ProcGen\) Architecture\s*$'
$perks = New-Object 'System.Collections.Generic.List[object]'
$perkNotes = New-Object 'System.Collections.Generic.List[object]'

foreach ($block in $perkBlocks) {
    if ($block.Label -notmatch '^(\d{2})$') { continue }
    $id = [int]$Matches[1]
    if ($id -lt 1 -or $id -gt 33) { continue }
    if ($block.Cells.Count -lt 4) { $failures.Add("perk $id : expected 4 cells, got $($block.Cells.Count)."); continue }

    $treeRaw = $block.Cells[1]
    $tree = if ($treeRaw -match 'Sneak') { 'SNEAK' }
            elseif ($treeRaw -match 'Hoarder') { 'HOARDER' }
            elseif ($treeRaw -match 'Alchemist') { 'ALCHEMIST' }
            elseif ($treeRaw -match 'Pry-Rat') { 'PRY_RAT' }
            elseif ($treeRaw -match 'Hobgoblin') { 'HOBGOBLIN' }
            else { 'UNIVERSAL' }

    $tier = $null
    if ($block.Cells[2] -match '^Core$') { $tier = 'CORE' }
    elseif ($block.Cells[2] -match '^T([123])$') { $tier = "T$($Matches[1])" }
    if ($null -eq $tier) { $failures.Add("perk $id : unknown tier '$($block.Cells[2])'."); continue }

    # The GDD numbers four floors. Each is now a theme of three floors.
    $effectText = $block.Cells[3] -replace 'Floor 3 cursed mist', 'Ashfall Ossuary cursed mist' -replace 'Floor 2.4 pressure', ('Floor 4' + [char]0x2013 + '12 pressure')
    $effectList = New-Object 'System.Collections.Generic.List[object]'

    if ($effectText -match 'W_max = (\d+(?:\.\d+)?) kg') {
        $kg = ConvertTo-Double -Text $Matches[1] -Path "perk $id kg"
        if ($safeLoadOverrides.ContainsKey($tree)) { $kg = $safeLoadOverrides[$tree] }
        $effectList.Add([ordered]@{ kind = 'SET_SAFE_LOAD'; kg = $kg })
    }
    if ($effectText -match '(\d+)[\u00D7x](\d+) sack grid') {
        $effectList.Add([ordered]@{ kind = 'SET_SACK_GRID'; cols = [int]$Matches[1]; rows = [int]$Matches[2] })
    }
    if ($effectText -match 'Max Sack Durability increased to (\d+(?:\.\d+)?)') {
        $effectList.Add([ordered]@{ kind = 'SET_MAX_SACK_DURABILITY'; value = ConvertTo-Double -Text $Matches[1] -Path "perk $id durability" })
    }
    if ($effectText -match 'threshold shifts from L = \d+(?:\.\d+)? to L = (\d+(?:\.\d+)?)') {
        $effectList.Add([ordered]@{ kind = 'SHIFT_TEAR_THRESHOLD'; toL = ConvertTo-Double -Text $Matches[1] -Path "perk $id tear threshold" })
    }
    if ($effectText -match 'Crouch-Creep move speed \+(\d+)%') {
        $effectList.Add([ordered]@{ kind = 'MOVE_SPEED_MULT'; mode = 'CROUCH'; value = 1 + (ConvertTo-Double -Text $Matches[1] -Path "perk $id crouch speed") / 100 })
    }
    if ($effectText -match 'corpse-strip duration [\u2212-](\d+)%') {
        $effectList.Add([ordered]@{ kind = 'STRIP_TIME_MULT'; value = 1 - (ConvertTo-Double -Text $Matches[1] -Path "perk $id strip time") / 100 })
    }
    if ($effectText -match 'Tax reduced from 15% to (\d+)%') {
        $effectList.Add([ordered]@{ kind = 'TAX_RATE_SET'; value = (ConvertTo-Double -Text $Matches[1] -Path "perk $id tax") / 100 })
    }
    if ($effectText -match '(\d+) dedicated 1[\u00D7x]1 Zero-Clink reagent slots') {
        $effectList.Add([ordered]@{ kind = 'REAGENT_SLOTS'; count = [int]$Matches[1]; zeroClink = $true })
    }
    if ($effectText -match 'Secret Pocket from 2[\u00D7x]1 to (\d+)[\u00D7x](\d+)') {
        $effectList.Add([ordered]@{ kind = 'SECRET_POCKET_GRID'; cols = [int]$Matches[1]; rows = [int]$Matches[2] })
    }
    if ($effectText -match 'reduces hero vision detection rate by (\d+)%') {
        $vision = [ordered]@{ kind = 'VISION_DETECTION_MULT'; value = 1 - (ConvertTo-Double -Text $Matches[1] -Path "perk $id vision") / 100 }
        if ($effectText -match 'Stationary crouch') { $vision.requires = 'DIMMED_STATIONARY' }
        $effectList.Add($vision)
    }
    if ($effectText -match 'cuts Orc, Skeleton & Trapsmith bribe costs by (\d+)%') {
        $effectList.Add([ordered]@{ kind = 'BRIBE_COST_MULT'; factions = @('ORC_BRUISER', 'SKELETON_CREW', 'TRAPSMITH'); value = 1 - (ConvertTo-Double -Text $Matches[1] -Path "perk $id bribe") / 100 })
    }
    if ($effectText -match 'no longer degrades item condition below Battle-Worn') {
        $effectList.Add([ordered]@{ kind = 'TEAR_CONDITION_FLOOR'; condition = 'BATTLE_WORN' })
    }

    if ($effectList.Count -eq 0) {
        $effectList.Add([ordered]@{ kind = 'SPECIAL'; hook = "gdd.perk.$id"; params = [ordered]@{ text = $effectText } })
    }

    $unlockKind = if ($treeRaw -match 'Innate') { 'INNATE' }
                  elseif ($tree -eq 'HOBGOBLIN') { 'RAID_SURVIVAL' }
                  else { 'XP' }

    $perks.Add([ordered]@{
        id      = $id
        name    = $block.Cells[0]
        tree    = $tree
        tier    = $tier
        effects = $effectList.ToArray()
        unlock  = [ordered]@{ kind = $unlockKind }
    })

    $perkNotes.Add([ordered]@{
        id    = $id
        name  = $block.Cells[0]
        tree  = $tree
        tier  = $tier
        typed = (($effectList | ForEach-Object { $_['kind'] }) -join ', ')
        text  = $effectText
    })
}

$perksPath = Join-Path (Join-Path $OutDir 'perks') 'perks.json'
New-Item -ItemType Directory -Force -Path (Split-Path $perksPath) | Out-Null
[System.IO.File]::WriteAllText($perksPath, (ConvertTo-Json -InputObject $perks.ToArray() -Depth 20) + [Environment]::NewLine, $utf8NoBom)

$perkNotesPath = Join-Path $ReportDir 'perks-notes.md'
$perkNotesReport = New-Object System.Text.StringBuilder
[void]$perkNotesReport.AppendLine('# Perk Review Notes')
[void]$perkNotesReport.AppendLine()
[void]$perkNotesReport.AppendLine('| ID | Name | Tree | Tier | Parsed effects | GDD text |')
[void]$perkNotesReport.AppendLine('|---|---|---|---|---|---|')
foreach ($entry in $perkNotes) {
    $cleanText = $entry['text'] -replace '\|', '\|'
    [void]$perkNotesReport.AppendLine("| $($entry['id']) | $($entry['name']) | $($entry['tree']) | $($entry['tier']) | $($entry['typed']) | $cleanText |")
}
[System.IO.File]::WriteAllText($perkNotesPath, $perkNotesReport.ToString(), $utf8NoBom)

function Expand-ItemIdRange {
    param([string]$Text)
    $ids = New-Object 'System.Collections.Generic.List[string]'
    if ($Text -match '#(\d{3})\s*[\u2013-]\s*#(\d{3})') {
        for ($n = [int]$Matches[1]; $n -le [int]$Matches[2]; $n++) { $ids.Add($n.ToString('000')) }
    }
    if ($Text -match 'Cursed items') {
        for ($n = 63; $n -le 76; $n++) { if (-not $ids.Contains($n.ToString('000'))) { $ids.Add($n.ToString('000')) } }
    }
    foreach ($match in [regex]::Matches($Text, '#(\d{3})')) {
        if (-not $ids.Contains($match.Groups[1].Value)) { $ids.Add($match.Groups[1].Value) }
    }
    return $ids
}

$denizenBlocks = Get-GddBlocks -Lines $lines -StartPattern '^4\. Mob Interactions, Specialist Rooms & Factions \(Expanded\)\s*$' -EndPattern '^5\. Character Variety'
$denizens = New-Object 'System.Collections.Generic.List[object]'
$denizenMeta = @{
    'ORC_BRUISER'             = @{ Name = 'Orc Bruisers';                Role = 'CORE_FACTION';       Floors = @('F1_SUNKEN_CISTERN','F2_CLOCKWORK_RELIQUARY','F3_ASHFALL_OSSUARY'); Rooms = @('HERO_SPINE_HUB','SKIRMISH'); Guard = 40; GuardBoost = 80 }
    'SKELETON_CREW'           = @{ Name = 'Skeleton Crews';              Role = 'CORE_FACTION';       Floors = @('F3_ASHFALL_OSSUARY'); Rooms = @('SKIRMISH','HIGH_SECURITY_VAULT') }
    'TRAPSMITH'               = @{ Name = 'Trapsmiths';                  Role = 'CORE_FACTION';       Floors = @('F1_SUNKEN_CISTERN','F2_CLOCKWORK_RELIQUARY','F3_ASHFALL_OSSUARY','F4_SOVEREIGNS_VAULT'); Rooms = @('SKIRMISH') }
    'BARNABY'                 = @{ Name = 'Barnaby the Mimic';           Role = 'NPC_BROKER';         Floors = @('F1_SUNKEN_CISTERN','F2_CLOCKWORK_RELIQUARY','F3_ASHFALL_OSSUARY','F4_SOVEREIGNS_VAULT'); Rooms = @('HERO_SPINE_HUB') }
    'CRUCIBLE_OOZE'           = @{ Name = 'Crucible Ooze';               Role = 'ANOMALY';            Floors = @('F1_SUNKEN_CISTERN','F2_CLOCKWORK_RELIQUARY','F3_ASHFALL_OSSUARY'); Rooms = @('SKIRMISH'); Chance = 0.15 }
    'HEX_WEAVER'              = @{ Name = 'Weeping Hex-Weaver';          Role = 'SPECIALIST_MONSTER'; Floors = @('F3_ASHFALL_OSSUARY'); Rooms = @('HEX_WEAVER_SHRINE'); Guaranteed = @(9) }
    'SKITTER_QUEEN_VESPERA'   = @{ Name = 'Skitter-Queen Vespera';       Role = 'SPECIALIST_MONSTER'; Floors = @('F1_SUNKEN_CISTERN','F2_CLOCKWORK_RELIQUARY','F3_ASHFALL_OSSUARY'); Rooms = @('SILK_VAULT_CAVERN') }
    'CLOCKWORK_TAX_CUSTODIAN' = @{ Name = 'Clockwork Tax-Custodian';     Role = 'AUTOMATON';          Floors = @('F2_CLOCKWORK_RELIQUARY','F4_SOVEREIGNS_VAULT'); Rooms = @('GRAND_HALL'); Guaranteed = @(12) }
    'CARRION_ROOKS'           = @{ Name = 'Gristle-Beak Carrion Rooks';  Role = 'RIVAL_SCAVENGER';    Floors = @('F2_CLOCKWORK_RELIQUARY','F3_ASHFALL_OSSUARY'); Rooms = @('CARRION_RAFTERS') }
    'SUMP_WARDEN_MURK'        = @{ Name = 'Sump-Warden Murk';            Role = 'SPECIALIST_MONSTER'; Floors = @('F1_SUNKEN_CISTERN'); Rooms = @('MURK_CANAL','SUMP_SLUICE_BASIN'); Guaranteed = @(3) }
}

foreach ($block in $denizenBlocks) {
    if ($block.Label -notmatch '^(?:\d\.\s+)?(Orc Bruisers|Skeleton Crews|Trapsmiths|Barnaby the Mimic|Crucible Ooze|Weeping Hex-Weaver|Skitter-Queen Vespera|Clockwork Tax-Custodian|Carrion Rooks|Sump-Warden Murk) \((?:Core|New)\)$') { continue }
    if ($block.Cells.Count -lt 4) { $failures.Add("denizen '$($block.Label)' : expected 4 cells."); continue }

    $id = if ($block.Label -match 'Orc Bruisers') { 'ORC_BRUISER' }
          elseif ($block.Label -match 'Skeleton Crews') { 'SKELETON_CREW' }
          elseif ($block.Label -match 'Trapsmiths') { 'TRAPSMITH' }
          elseif ($block.Label -match 'Barnaby') { 'BARNABY' }
          elseif ($block.Label -match 'Crucible Ooze') { 'CRUCIBLE_OOZE' }
          elseif ($block.Label -match 'Weeping Hex-Weaver') { 'HEX_WEAVER' }
          elseif ($block.Label -match 'Skitter-Queen Vespera') { 'SKITTER_QUEEN_VESPERA' }
          elseif ($block.Label -match 'Clockwork Tax-Custodian') { 'CLOCKWORK_TAX_CUSTODIAN' }
          elseif ($block.Label -match 'Carrion Rooks') { 'CARRION_ROOKS' }
          else { 'SUMP_WARDEN_MURK' }

    if ($denizens | Where-Object { $_['id'] -eq $id }) { $failures.Add("denizen $id : duplicate row."); continue }

    $meta = $denizenMeta[$id]
    $senses = [ordered]@{ sight = $true; hearing = $true }
    if ($id -eq 'CRUCIBLE_OOZE') { $senses['sight'] = $false; $senses['scent'] = $true; $senses['metallicClinkMin'] = 3 }
    if ($id -eq 'SKITTER_QUEEN_VESPERA') { $senses['sight'] = $false; $senses['webTremor'] = $true }
    if ($id -eq 'SUMP_WARDEN_MURK') { $senses['sight'] = $false; $senses['waterSplash'] = $true }

    $bribeIds = Expand-ItemIdRange -Text $block.Cells[2]
    $bribe = [ordered]@{ accepts = @($bribeIds) }
    if ($block.Cells[2] -match 'leeches') { $bribe['altCurrency'] = 'LEECHES' }
    if ($meta.ContainsKey('Guard')) { $bribe['guardSeconds'] = $meta.Guard }
    if ($meta.ContainsKey('GuardBoost')) { $bribe['guardSecondsBoosted'] = $meta.GuardBoost }

    $spawn = [ordered]@{ baseChance = if ($meta.ContainsKey('Chance')) { $meta.Chance } else { 1.0 } }
    if ($meta.ContainsKey('Guaranteed')) { $spawn['guaranteedFloors'] = @($meta.Guaranteed) }

    $relations = [ordered]@{ HERO_PARTY = 'HOSTILE'; GOBLIN_PLAYER = 'NEUTRAL' }
    if ($id -eq 'BARNABY') { $relations['GOBLIN_PLAYER'] = 'FRIENDLY' }

    $denizens.Add([ordered]@{
        id               = $id
        displayName      = $meta.Name
        role             = $meta.Role
        habitats         = @($meta.Floors)
        roomArchetypes   = @($meta.Rooms)
        senses           = $senses
        aggroTriggers    = @($block.Cells[1] -split '\s*/\s*' | Where-Object { $_ })
        bribe            = $bribe
        signatureExploit = $block.Cells[3]
        spawn            = $spawn
        relations        = $relations
    })
}

$denizensPath = Join-Path (Join-Path $OutDir 'denizens') 'denizens.json'
New-Item -ItemType Directory -Force -Path (Split-Path $denizensPath) | Out-Null
[System.IO.File]::WriteAllText($denizensPath, (ConvertTo-Json -InputObject $denizens.ToArray() -Depth 20) + [Environment]::NewLine, $utf8NoBom)

$catalogsReport = New-Object System.Text.StringBuilder
[void]$catalogsReport.AppendLine('# GDD Import Report - Catalogs')
[void]$catalogsReport.AppendLine()
[void]$catalogsReport.AppendLine("- Floors parsed: $($floors.Count) / 4")
[void]$catalogsReport.AppendLine("- Goblin variants parsed: $($variants.Count) / 5")
[void]$catalogsReport.AppendLine("- Perks parsed: $($perks.Count) / 33")
[void]$catalogsReport.AppendLine("- Denizens parsed: $($denizens.Count) / 10")
[void]$catalogsReport.AppendLine('- Each theme covers three floors. Loot per floor is the old theme budget x 1.33 / 3.')
[void]$catalogsReport.AppendLine('- Review: 23 perk effects fell back to SPECIAL drafts; see perks-notes.md.')
[System.IO.File]::WriteAllText((Join-Path $ReportDir 'catalogs-report.md'), $catalogsReport.ToString(), $utf8NoBom)

$categoryCounts = @{}
foreach ($item in $sorted) {
    $key = $item['category']
    if (-not $categoryCounts.ContainsKey($key)) { $categoryCounts[$key] = 0 }
    $categoryCounts[$key]++
}

$tierCounts = @{}
foreach ($item in $sorted) {
    $key = $item['tier']
    if (-not $tierCounts.ContainsKey($key)) { $tierCounts[$key] = 0 }
    $tierCounts[$key]++
}

$report = New-Object System.Text.StringBuilder
[void]$report.AppendLine('# GDD Import Report - Items')
[void]$report.AppendLine()
[void]$report.AppendLine("- Source: ``$InputPath``")
[void]$report.AppendLine("- Generated: $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')")
[void]$report.AppendLine("- Items parsed: $($sorted.Count) / 108")
[void]$report.AppendLine("- Category counts: " + (($categoryCounts.GetEnumerator() | Sort-Object Name | ForEach-Object { "$($_.Key)=$($_.Value)" }) -join ', '))
[void]$report.AppendLine("- Tier counts: " + (($tierCounts.GetEnumerator() | Sort-Object Name | ForEach-Object { "$($_.Key)=$($_.Value)" }) -join ', '))
[void]$report.AppendLine("- Overrides applied: $overrideCount")
[void]$report.AppendLine("- Curses applied: $curseCount")
[void]$report.AppendLine("- Failures: $($failures.Count)")
[void]$report.AppendLine()
[void]$report.AppendLine('## Failures')
[void]$report.AppendLine()
if ($failures.Count -eq 0) {
    [void]$report.AppendLine('None.')
}
else {
    foreach ($failure in $failures) { [void]$report.AppendLine("- $failure") }
}
[System.IO.File]::WriteAllText($reportPath, $report.ToString(), $utf8NoBom)

$notesReport = New-Object System.Text.StringBuilder
[void]$notesReport.AppendLine('# Item Review Notes')
[void]$notesReport.AppendLine()
[void]$notesReport.AppendLine('| ID | Name | GDD note |')
[void]$notesReport.AppendLine('|---|---|---|')
foreach ($entry in $notes) {
    $cleanNote = $entry['note'] -replace '\|', '\|'
    [void]$notesReport.AppendLine("| $($entry['id']) | $($entry['name']) | $cleanNote |")
}
[System.IO.File]::WriteAllText($notesPath, $notesReport.ToString(), $utf8NoBom)

Write-Host "Wrote $itemsPath ($($sorted.Count) items)."
Write-Host "Wrote $reportPath."
Write-Host "Wrote $notesPath."

if ($failures.Count -gt 0 -or $sorted.Count -ne 108) {
    Write-Error "GDD import incomplete: $($sorted.Count)/108 items, $($failures.Count) failures."
    exit 1
}
