using Godot;

namespace LGS.Game;

/// <summary>The drawn frames, buttons and bars, from the ui.* pictures. New pictures need no change here.</summary>
public sealed class Skin
{
    /// <summary>A button that shows what is picked now.</summary>
    public const string ChosenButton = "ChosenButton";

    /// <summary>A panel with a thin frame, for the edges of the screen.</summary>
    public const string SlimPanel = "SlimPanel";

    /// <summary>How thick the burlap border of the sack is.</summary>
    public const float SackRim = 26;

    /// <summary>The cloth around the squares of the sack, the secret pocket and the potion slots.</summary>
    public const float SquaresRim = 4;

    public const float PatchRim = 8;

    public const float BarHeight = 20;

    private static readonly Vector2 BarRim = new(8, 4);

    private readonly GameData _data;
    private readonly Dictionary<string, StyleBoxTexture> _frames = [];

    public Skin(GameData data)
    {
        _data = data;
        Theme = MakeTheme();
    }

    /// <summary>Set this on the top control of every screen. All buttons, panels and scroll bars below it follow.</summary>
    public Theme Theme { get; }

    /// <summary>A picture that fits any size: its edges stay as they are and its middle repeats.</summary>
    public StyleBoxTexture Frame(string key)
    {
        if (!_frames.TryGetValue(key, out var frame))
        {
            _frames[key] = frame = MakeFrame(key, 0, 0);
        }

        return frame;
    }

    /// <param name="fill">The key of what is in the bar, such as ui.bar.health.</param>
    /// <param name="share">0 to 1.</param>
    public void DrawBar(CanvasItem on, Rect2 bar, string fill, double share)
    {
        on.DrawStyleBox(Frame("ui.bar.frame"), bar);
        var full = bar.Size - (BarRim * 2);
        var filled = new Vector2(Mathf.Round(full.X * (float)Math.Clamp(share, 0, 1)), full.Y);
        if (filled.X > 0)
        {
            on.DrawStyleBox(Frame(fill), new Rect2(bar.Position + BarRim, filled));
        }
    }

    private StyleBoxTexture MakeFrame(string key, float padX, float padY)
    {
        var (atlas, region) = _data.Picture(key);
        var frame = new StyleBoxTexture
        {
            Texture = atlas,
            RegionRect = region,
            AxisStretchHorizontal = StyleBoxTexture.AxisStretchMode.Tile,
            AxisStretchVertical = StyleBoxTexture.AxisStretchMode.Tile,
        };
        if (_data.SliceOf(key) is [var left, var top, var right, var bottom])
        {
            frame.TextureMarginLeft = left;
            frame.TextureMarginTop = top;
            frame.TextureMarginRight = right;
            frame.TextureMarginBottom = bottom;
        }

        (frame.ContentMarginLeft, frame.ContentMarginRight) = (padX, padX);
        (frame.ContentMarginTop, frame.ContentMarginBottom) = (padY, padY);
        return frame;
    }

    private Theme MakeTheme()
    {
        var theme = new Theme();
        Buttons(theme, "Button", "ui.button.normal");
        theme.SetTypeVariation(ChosenButton, "Button");
        Buttons(theme, ChosenButton, "ui.button.chosen");
        theme.SetStylebox("panel", "PanelContainer", MakeFrame("ui.panel.board", 24, 20));
        theme.SetTypeVariation(SlimPanel, "PanelContainer");
        theme.SetStylebox("panel", SlimPanel, MakeFrame("ui.panel.slim", 16, 12));
        theme.SetStylebox("separator", "HSeparator", MakeFrame("ui.rule.stitch", 0, 2));
        theme.SetConstant("separation", "HSeparator", 12);
        theme.SetStylebox("scroll", "VScrollBar", MakeFrame("ui.scroll.track", 6, 4));
        theme.SetStylebox("grabber", "VScrollBar", MakeFrame("ui.scroll.grabber", 6, 8));
        theme.SetStylebox("grabber_highlight", "VScrollBar", MakeFrame("ui.scroll.grabber-hover", 6, 8));
        theme.SetStylebox("grabber_pressed", "VScrollBar", MakeFrame("ui.scroll.grabber-hover", 6, 8));
        theme.SetConstant("scrollbar_h_separation", "ScrollContainer", 10);
        theme.SetStylebox("panel", "TooltipPanel", MakeFrame("ui.panel.slim", 14, 10));
        theme.SetColor("font_color", "TooltipLabel", Look.Ivory);
        theme.SetFontSize("font_size", "TooltipLabel", 14);
        return theme;
    }

    private void Buttons(Theme theme, string type, string normal)
    {
        foreach (var (state, key, color) in new[]
        {
            ("normal", normal, Look.Ivory),
            ("hover", "ui.button.hover", Look.Ivory),
            ("pressed", "ui.button.pressed", Look.Amber),
            ("disabled", "ui.button.disabled", Look.Steel),
        })
        {
            theme.SetStylebox(state, type, MakeFrame(key, 14, 4));
            theme.SetColor(state == "normal" ? "font_color" : $"font_{state}_color", type, color);
        }
    }
}
