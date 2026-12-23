using Godot;
using LGS.Art;
using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Game;

/// <summary>Everything loaded once: catalogs, numbers and pictures.</summary>
public sealed class GameData
{
    private readonly ArtRegistry _art;
    private readonly Dictionary<string, Texture2D> _atlases = [];
    private readonly ValuationRules _valuation;

    public GameData()
    {
        var root = FindRoot();
        var data = Path.Combine(root, "data");
        Catalog = CatalogLoader.LoadFromDirectory(data);
        Tuning = TuningLoader.LoadFromFile(Path.Combine(data, "tuning", "balance.json"));
        _valuation = new ValuationRules(Tuning);
        _art = ArtRegistry.Parse(File.ReadAllText(Path.Combine(root, "manifests", "art", "art_manifest.json")));
        Skin = new Skin(this);
    }

    public CatalogBundle Catalog { get; }

    public Tuning Tuning { get; }

    public Skin Skin { get; }

    public static string UserFolder => ProjectSettings.GlobalizePath("user://");

    public ItemDef Def(ItemInstance item) => Catalog.Items[item.DefId];

    public int Worth(ItemInstance item) => (int)_valuation.GrossGP(new LootItem(Def(item), item));

    /// <summary>What the player may know about an item, on a few short lines.</summary>
    /// <param name="perks">Of the goblin who carries it.</param>
    public string Describe(ItemInstance item, GoblinPerks perks)
    {
        var def = Def(item);
        var lines = new List<string> { Name(item), $"{CurseRules.WeightKg(def, item):0.##} kg, worth {Worth(item)} gold" };
        if (def.Clink > 0)
        {
            lines.Add(item.Wrap is null ? $"Clinks ({def.Clink})" : "Wrapped, so it does not clink");
        }

        if (def.SharpBorderPenalty is > 0)
        {
            lines.Add("Sharp: tears the sack more easily at its edge");
        }

        if (IsCursed(item))
        {
            lines.AddRange(def.Curse!.Effects.Select(effect => $"Cursed: {Tell(effect, perks)}"));
            if (item.CurseState is { AsleepSeconds: > 0 } asleep)
            {
                lines.Add($"The curse sleeps for {Math.Ceiling(asleep.AsleepSeconds)} s");
            }
        }

        if (WhatItDoes(item.DefId) is { } use)
        {
            lines.Add(use);
        }

        if (item is { AffixTier: not null, Identified: false })
        {
            lines.Add("Has a hidden bonus");
        }

        return string.Join('\n', lines);
    }

    private string? WhatItDoes(string id) => id switch
    {
        SupplyIds.HealingDraught => $"Drink: {N("use.draught.health")} health over {N("use.draught.seconds")} s",
        SupplyIds.RatJerky => $"Eat: {N("use.jerky.health")} health",
        SupplyIds.StaminaTonic => $"Drink: {N("use.tonic.stamina")} stamina over {N("use.tonic.seconds")} s",
        SupplyIds.ElixirOfHaste => $"Drink: {(Tuning.Value("use.haste.speedMult") - 1) * 100:0}% faster for {N("use.haste.seconds")} s",
        SupplyIds.CaveShroom =>
            $"Eat: pick up, open and mend {N("use.shroom.workSpeedMult")} times as fast for {N("use.shroom.seconds")} s",
        SupplyIds.LiquidShadow =>
            $"Drink: heroes can't see you for {N("use.shadow.seconds")} s, except in the Mage's bright light. They still hear you",
        SupplyIds.AntivenomMoss => "Eat: cures poison",
        SupplyIds.SmokeBomb => $"Throw: nobody sees through the cloud for {N("use.smoke.seconds")} s",
        SupplyIds.FlashEgg =>
            $"Throw: blinds heroes up to {N("use.flash.rangeM")} m in front of you for {N("use.flash.blindSeconds")} s. Heard {N("use.flash.noiseM")} m away",
        SupplyIds.DecoyCracker => $"Throw: heroes within {N("use.decoy.noiseM")} m go and look, unless they chase you",
        SupplyIds.StenchGourd =>
            $"Throw: heroes leave their camp for {N("use.stench.seconds")} s. You can't catch your breath in the stink",
        SupplyIds.BatGrease => $"Throw: running heroes slip and fall, except the Vanguard. Lasts {N("use.grease.seconds")} s",
        SupplyIds.TarBladder =>
            $"Throw: holds each hero for {N("use.tar.holdSeconds")} s. Lasts {N("use.tar.seconds")} s",
        SupplyIds.PianoWire => "Lay at your feet: trips the first hero who crosses it, except the Vanguard",
        SupplyIds.HolyWater =>
            $"Throw: stuns skeletons for {N("use.holy.stunSeconds")} s. Or drag it onto a cursed item: the curse sleeps for {N("use.holy.curseSleepSeconds")} s",
        SupplyIds.MuffleWax => "Drag it onto an item: silent until you get home",
        SupplyIds.SilkWrap => "Drag it onto an item: silent until you get home, and it can't fall out of a torn sack",
        "101" => "Armour comes off bodies twice as fast",
        _ => null,
    };

    /// <summary>One or two words for a supply on a number key.</summary>
    public static string ShortName(string id) => id switch
    {
        SupplyIds.HealingDraught => "Healing",
        SupplyIds.StaminaTonic => "Tonic",
        SupplyIds.BatGrease => "Grease",
        SupplyIds.SmokeBomb => "Smoke",
        SupplyIds.FlashEgg => "Flash",
        SupplyIds.StenchGourd => "Stench",
        SupplyIds.HolyWater => "Holy water",
        SupplyIds.LiquidShadow => "Shadow",
        SupplyIds.TarBladder => "Tar",
        SupplyIds.RatJerky => "Jerky",
        SupplyIds.CaveShroom => "Shroom",
        SupplyIds.DecoyCracker => "Decoy",
        SupplyIds.MuffleWax => "Wax",
        SupplyIds.AntivenomMoss => "Moss",
        SupplyIds.ElixirOfHaste => "Haste",
        SupplyIds.PianoWire => "Wire",
        SupplyIds.SilkWrap => "Silk",
        _ => "",
    };

    private string N(string key) => $"{Tuning.Value(key):0.#}";

    private static string Tell(CurseEffect effect, GoblinPerks perks) => effect switch
    {
        WeightGrowthCurseEffect grow => $"gains {grow.KgPerMinute * perks.CursePace:0.##} kg a minute, up to {grow.MaxKg:0.#} kg",
        NoisePulseCurseEffect pulse => $"rattles every {pulse.EverySeconds / perks.CursePace:0} s, heard {pulse.RadiusM:0} m away",
        HpOnGridMoveCurseEffect bite => $"bites for {perks.CurseDamage(bite.Damage)} health when you move or turn it",
        HpDrainCurseEffect drain => $"takes {perks.CurseDamage(drain.Damage)} health every {drain.EverySeconds / perks.CursePace:0} s",
        RequireUiFlipCurseEffect flip => $"flip it with R within {flip.EverySeconds / perks.CursePace:0} s, or lose {perks.CurseDamage(flip.FailDamage)} health",
        GridLockCurseEffect => "can't be moved or dropped",
        VentLockCurseEffect => "you can't enter vents",
        AudioParanoiaCurseEffect => "shows false warnings",
        GoldDrainCurseEffect eat =>
            $"eats {eat.GpPerMinute * perks.CursePace:0.#} gold a minute from a coin pouch beside it, and is worth {eat.ResaleBonusPerMeal} more each time",
        RevealToFactionCurseEffect => "Skeletons attack on sight, bone or no bone",
        TorchSnubCurseEffect snub => $"puts out hero torches within {snub.RadiusM:0} m",
        SpecialCurseEffect { Hook: "curse:heavy-conscience" } => "far heavier than it looks",
        SpecialCurseEffect { Hook: "curse:one-shot-wail" } => "screams once when it first goes in the sack",
        SpecialCurseEffect { Hook: "curse:noise-on-action" } => "wails when you sprint",
        _ => "something is wrong with it",
    };

    public string Name(ItemInstance item)
    {
        var condition = item.Condition switch
        {
            ConditionTier.SHATTERED => " (shattered)",
            ConditionTier.BATTLE_WORN => " (worn)",
            ConditionTier.MASTERWORK => " (masterwork)",
            _ => "",
        };
        return Def(item).Name + condition + (item.StackUnits > 1 ? $" x{item.StackUnits}" : "");
    }

    public bool IsCursed(ItemInstance item) => Def(item).Curse is not null && item.CurseState is not { Active: false };

    /// <summary>A picture by its key. Keys without art give the picture for missing ones.</summary>
    public (Texture2D Atlas, Rect2 Region) Picture(string key)
    {
        var entry = _art.Get(key);
        if (!_atlases.TryGetValue(entry.Atlas, out var atlas))
        {
            atlas = GD.Load<Texture2D>($"res://{entry.Atlas}");
            _atlases[entry.Atlas] = atlas;
        }

        return (atlas, new Rect2(entry.X, entry.Y, entry.Width, entry.Height));
    }

    /// <summary>The edges of a frame that never repeat: left, top, right and bottom. Null for other pictures.</summary>
    public IReadOnlyList<int>? SliceOf(string key) => _art.Get(key).Slice;

    /// <summary>The data sits next to an exported game, and one folder up from the project while developing.</summary>
    private static string FindRoot()
    {
        string[] places = [Path.GetDirectoryName(OS.GetExecutablePath())!, ProjectSettings.GlobalizePath("res://..")];
        return places.FirstOrDefault(place => Directory.Exists(Path.Combine(place, "data", "tuning")))
            ?? throw new DirectoryNotFoundException("The game's data folder is missing.");
    }
}
