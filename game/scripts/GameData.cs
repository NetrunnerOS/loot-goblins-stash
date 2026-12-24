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
    private readonly Dictionary<string, float> _heights = [];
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
        Items = new ItemText(this);
    }

    public CatalogBundle Catalog { get; }

    public Tuning Tuning { get; }

    public Skin Skin { get; }

    public ItemText Items { get; }

    public SeenTips Tips { get; } = new();

    public static string UserFolder => ProjectSettings.GlobalizePath("user://");

    public ItemDef Def(ItemInstance item) => Catalog.Items[item.DefId];

    public int Worth(ItemInstance item) => (int)_valuation.GrossGP(new LootItem(Def(item), item));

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

    /// <summary>What to say when a goblin is unlocked.</summary>
    public string Joins(GoblinVariantId goblin) => $"The {Catalog.GoblinVariants[goblin].DisplayName} joins you!";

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

    public bool HasPicture(string key) => _art.Contains(key);

    /// <summary>The spot of a picture that stands on the floor, in pixels from its top left corner.</summary>
    public Vector2 PivotOf(string key)
    {
        var entry = _art.Get(key);
        return new Vector2((float)entry.Pivot[0] * entry.Width, (float)entry.Pivot[1] * entry.Height);
    }

    /// <summary>How far a body reaches above the spot it stands on, in pixels.</summary>
    public float HeightOf(string key)
    {
        if (!_heights.TryGetValue(key, out var height))
        {
            var (atlas, region) = Picture(key);
            height = PivotOf(key).Y - atlas.GetImage().GetRegion((Rect2I)region).GetUsedRect().Position.Y;
            _heights[key] = height;
        }

        return height;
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
