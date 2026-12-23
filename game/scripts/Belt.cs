using System.Text.Json;
using Godot;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;
using LGS.Headless;

namespace LGS.Game;

/// <summary>
/// The number keys 1 to 5, and the kind of supply on each. New kinds go on free keys by themselves. What the player
/// puts on a key stays there, also in later runs.
/// </summary>
public partial class Belt : Control
{
    public const int Keys = 5;

    private const float Slot = 56;
    private const float Gap = 10;
    private const float NameHeight = 16;

    /// <summary>A key keeps an item that is used up for a moment, so that pressing twice never uses something else.</summary>
    private const ulong KeepMilliseconds = 2000;

    private readonly GameData _data = null!;
    private readonly HeadlessRun _run = null!;
    private readonly string?[] _kinds = new string?[Keys];
    private readonly bool[] _picked = new bool[Keys];
    private readonly ulong[] _lastSeen = new ulong[Keys];

    public Belt()
    {
    }

    public Belt(GameData data, HeadlessRun run)
    {
        _data = data;
        _run = run;
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.CenterBottom);
        var width = (Keys * Slot) + ((Keys - 1) * Gap);
        OffsetLeft = -width / 2;
        OffsetRight = width / 2;
        OffsetTop = -Slot - NameHeight - 6;
        OffsetBottom = -6;
        Load();
        Refresh();
    }

    /// <summary>True when something on a key can be thrown right now.</summary>
    public bool CanThrow => _kinds.Any(kind => kind is not null && Supplies.IsThrown(kind) && Carried(kind).Any());

    private static string FilePath => Path.Combine(GameData.UserFolder, "keys.json");

    /// <summary>True for everything that a number key can use.</summary>
    public static bool Fits(string defId) =>
        FoodRules.IsFood(defId) || Supplies.IsThrown(defId) || Supplies.IsPutOn(defId) || Supplies.IsUsedInPlace(defId) ||
        defId is SupplyIds.EffigyHex or TreasureIds.RoyalWrit;

    /// <param name="key">0 to 4.</param>
    public string? KindOn(int key) => _kinds[key];

    /// <returns>0 to 4, or null when that kind is on no key.</returns>
    public int? KeyOf(string defId) => Array.IndexOf(_kinds, defId) is >= 0 and var key ? key : null;

    public SackItem? ItemOn(int key) => _kinds[key] is { } kind ? Carried(kind).FirstOrDefault() : null;

    /// <summary>Puts a kind of supply on a key. When it was on another one, the two keys swap.</summary>
    public void Put(int key, string defId)
    {
        var old = Array.IndexOf(_kinds, defId);
        if (old >= 0)
        {
            (_kinds[old], _picked[old], _lastSeen[old]) = (_kinds[key], _picked[key], _lastSeen[key]);
        }

        (_kinds[key], _picked[key]) = (defId, true);
        Refresh();
        Save();
    }

    /// <summary>Call this after every action.</summary>
    public void Refresh()
    {
        if (_run.Campaign.Run is not { } run)
        {
            return;
        }

        for (var key = 0; key < Keys; key++)
        {
            if (ItemOn(key) is not null)
            {
                _lastSeen[key] = Time.GetTicksMsec();
            }
            else if (!_picked[key] && Time.GetTicksMsec() - _lastSeen[key] > KeepMilliseconds)
            {
                _kinds[key] = null;
            }
        }

        foreach (var kind in run.Sack.Items.Select(item => item.Def.Id).Where(id => Fits(id) && !_kinds.Contains(id)).Distinct())
        {
            var free = Array.IndexOf(_kinds, null);
            if (free < 0)
            {
                break;
            }

            (_kinds[free], _lastSeen[free]) = (kind, Time.GetTicksMsec());
        }

        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_run.Campaign.Run is null)
        {
            return;
        }

        for (var key = 0; key < Keys; key++)
        {
            var frame = new Rect2(key * (Slot + Gap), 0, Slot, Slot);
            DrawStyleBox(_data.Skin.Frame(_kinds[key] is null ? "ui.belt.slot-empty" : "ui.belt.slot"), frame);
            if (_kinds[key] is { } kind)
            {
                DrawKind(frame, kind);
            }

            Words(frame.Position + new Vector2(5, 14), $"{key + 1}", Look.Amber);
        }
    }

    private void DrawKind(Rect2 frame, string kind)
    {
        var count = Carried(kind).Sum(item => item.Instance.StackUnits);
        var (atlas, region) = _data.Picture($"item.icon.{kind}");
        var size = region.Size * Math.Min(1, (Slot - 8) / Math.Max(region.Size.X, region.Size.Y));
        DrawTextureRectRegion(
            atlas, new Rect2(frame.GetCenter() - (size / 2), size), region, count > 0 ? Colors.White : new Color(1, 1, 1, 0.25f));

        // Fills up until the next one can be thrown, or the hammer can slam again.
        var goblin = _run.Play.Goblin;
        var wait = Math.Max(
            goblin.UseSeconds / _data.Tuning.Value("use.everySeconds"),
            kind == TreasureIds.Runehammer ? goblin.SlamSeconds / _data.Tuning.Value("use.slam.everySeconds") : 0);
        if (count > 0 && wait > 0 && !FoodRules.IsFood(kind))
        {
            DrawRect(frame with { Size = new Vector2(Slot, Slot * (float)wait) }, new Color(Look.Ink, 0.6f));
        }

        Words(frame.End - new Vector2(16, 5), $"{count}", Look.Ivory);
        var name = frame.Position + new Vector2(-10, Slot + NameHeight - 3);
        DrawStringOutline(
            ThemeDB.FallbackFont, name, ItemText.ShortName(kind), HorizontalAlignment.Center, Slot + 20, 12, 5, Look.Ink);
        DrawString(ThemeDB.FallbackFont, name, ItemText.ShortName(kind), HorizontalAlignment.Center, Slot + 20, 12, Look.Ivory);
    }

    private void Words(Vector2 at, string words, Color color)
    {
        DrawStringOutline(ThemeDB.FallbackFont, at, words, fontSize: 14, size: 5, modulate: Look.Ink);
        DrawString(ThemeDB.FallbackFont, at, words, fontSize: 14, modulate: color);
    }

    private IEnumerable<SackItem> Carried(string kind) =>
        _run.Campaign.Run is { } run ? run.Sack.Items.Where(item => item.Def.Id == kind) : [];

    /// <summary>Without a readable file, all keys are free.</summary>
    private void Load()
    {
        try
        {
            var kinds = File.Exists(FilePath) ? JsonSerializer.Deserialize<string?[]>(File.ReadAllText(FilePath)) ?? [] : [];
            foreach (var (kind, key) in kinds.Take(Keys).Select((kind, key) => (kind, key)))
            {
                if (kind is not null && Fits(kind) && !_kinds.Contains(kind))
                {
                    (_kinds[key], _picked[key]) = (kind, true);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            GD.PushWarning($"The keys 1 to 5 were not loaded: {ex.Message}");
        }
    }

    private void Save()
    {
        try
        {
            File.WriteAllText(FilePath, JsonSerializer.Serialize(_kinds.Select((kind, key) => _picked[key] ? kind : null)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"The keys 1 to 5 were not saved: {ex.Message}");
        }
    }
}
