using Godot;
using LGS.Art;
using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Game;

/// <summary>Everything loaded once: catalogs, numbers and pictures.</summary>
public sealed class GameData
{
    private readonly string _tuningFile;
    private readonly ArtRegistry _art;
    private readonly Dictionary<string, Texture2D> _atlases = [];
    private readonly ValuationRules _valuation;

    public GameData()
    {
        var root = FindRoot();
        var data = Path.Combine(root, "data");
        Catalog = CatalogLoader.LoadFromDirectory(data);
        _tuningFile = Path.Combine(data, "tuning", "balance.json");
        Tuning = TuningLoader.LoadFromFile(_tuningFile);
        _valuation = new ValuationRules(Tuning);
        _art = ArtRegistry.Parse(File.ReadAllText(Path.Combine(root, "manifests", "art", "art_manifest.json")));
    }

    public CatalogBundle Catalog { get; }

    public Tuning Tuning { get; private set; }

    // TRIAL ONLY, not for main: compare walking speeds by hand.
    private static readonly double[] TrialSpeeds = [1, 1.33, 1.5, 1.75, 2];
    private int _trial;

    public string TrialName => _trial == 0 ? "as it was" : $"+{(TrialSpeeds[_trial] - 1) * 100:0}%";

    public void NextTrialSpeed()
    {
        _trial = (_trial + 1) % TrialSpeeds.Length;
        var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(_tuningFile))!;
        var walk = json["constants"]!["movement.walkMetresPerSecond"]!;
        walk["value"] = walk["value"]!.GetValue<double>() * TrialSpeeds[_trial];
        Tuning = TuningLoader.Load(json.ToJsonString());
    }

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

    private static string? WhatItDoes(string id) => id switch
    {
        "091" => "Right-click to chew: cures poison",
        "101" => "Armour comes off bodies twice as fast",
        _ => null,
    };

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

    /// <summary>The data sits next to an exported game, and one folder up from the project while developing.</summary>
    private static string FindRoot()
    {
        string[] places = [Path.GetDirectoryName(OS.GetExecutablePath())!, ProjectSettings.GlobalizePath("res://..")];
        return places.FirstOrDefault(place => Directory.Exists(Path.Combine(place, "data", "tuning")))
            ?? throw new DirectoryNotFoundException("The game's data folder is missing.");
    }
}
