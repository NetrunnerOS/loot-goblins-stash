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
    }

    public CatalogBundle Catalog { get; }

    public Tuning Tuning { get; }

    public static string UserFolder => ProjectSettings.GlobalizePath("user://");

    public ItemDef Def(ItemInstance item) => Catalog.Items[item.DefId];

    public int Worth(ItemInstance item) => (int)_valuation.GrossGP(new LootItem(Def(item), item));

    /// <summary>What the player may know about an item, on a few short lines.</summary>
    public string Describe(ItemInstance item)
    {
        var def = Def(item);
        var lines = new List<string> { Name(item), $"{def.WeightKg:0.##} kg, worth {Worth(item)} gold" };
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
            lines.Add("Cursed");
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
