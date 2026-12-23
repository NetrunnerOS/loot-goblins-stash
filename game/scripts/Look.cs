using Godot;
using LGS.Core.Model;
using LGS.HeroAI;

namespace LGS.Game;

/// <summary>Colours from manifests/art/palette.json, the isometric view, and ready-made controls.</summary>
public static class Look
{
    public static readonly Color Ink = new("#16141A");
    public static readonly Color Panel = new("#26222C");
    public static readonly Color Slate = new("#3A424E");
    public static readonly Color SlateLight = new("#636D7A");
    public static readonly Color Ivory = new("#F3EAD6");
    public static readonly Color Burlap = new("#7C5D3F");
    public static readonly Color BurlapDark = new("#4E3928");
    public static readonly Color Amber = new("#E59A3C");
    public static readonly Color Gold = new("#D9A738");
    public static readonly Color Steel = new("#9BA5B0");
    public static readonly Color Goblin = new("#647D3E");
    public static readonly Color Hobgoblin = new("#A95B30");
    public static readonly Color Oak = new("#5C3A24");
    public static readonly Color Violet = new("#9D4EDD");
    public static readonly Color Green = new("#58B847");
    public static readonly Color Red = new("#9E2A2B");
    public static readonly Color Teal = new("#264653");
    public static readonly Color Bone = new("#C8BFA8");

    /// <summary>Half a floor tile, as in the art rules: a tile is 64 x 32 pixels and 2 m wide.</summary>
    public static readonly Vector2 HalfTile = new(32, 16);

    public static Vector2 ToScreen(WorldPoint point) =>
        new((float)(point.X - point.Y) / (float)WorldPoint.TileM * HalfTile.X, (float)(point.X + point.Y) / (float)WorldPoint.TileM * HalfTile.Y);

    /// <summary>The spot on the floor that is drawn at a place on the screen.</summary>
    public static WorldPoint FromScreen(Vector2 at)
    {
        var (sum, difference) = (at.Y / HalfTile.Y * WorldPoint.TileM, at.X / HalfTile.X * WorldPoint.TileM);
        return new WorldPoint((sum + difference) / 2, (sum - difference) / 2);
    }

    public static Vector2 MiddleOf(GridPoint tile) => ToScreen(WorldPoint.MiddleOf(tile));

    public static Label Text(string text = "", int size = 16, Color? color = null)
    {
        var label = new Label { Text = text, MouseFilter = Control.MouseFilterEnum.Ignore };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color ?? Ivory);
        return label;
    }

    /// <summary>A button that never takes the keyboard, so that Space and E stay with the goblin.</summary>
    public static Button Button(string text, Action pressed, bool enabled = true)
    {
        var button = new Button
        {
            Text = text, Disabled = !enabled, FocusMode = Control.FocusModeEnum.None, Alignment = HorizontalAlignment.Left,
        };
        button.Pressed += pressed;
        return button;
    }

    public static PanelContainer Box(Control content, Color? background = null)
    {
        var box = new PanelContainer();
        box.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = background ?? new Color(Panel, 0.95f),
            BorderColor = Burlap,
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            ContentMarginLeft = 14,
            ContentMarginRight = 14,
            ContentMarginTop = 10,
            ContentMarginBottom = 10,
        });
        box.AddChild(content);
        return box;
    }

    public static void Clear(Node parent)
    {
        foreach (var child in parent.GetChildren())
        {
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }
}
