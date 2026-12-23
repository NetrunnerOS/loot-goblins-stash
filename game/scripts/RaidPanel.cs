using Godot;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Headless;
using LGS.HeroAI;
using LGS.StashRaid;

namespace LGS.Game;

/// <summary>The raid at a glance, at the top of the screen: morale, what the raiders do, and a small map with traps and everyone on it.</summary>
public partial class RaidPanel : Control
{
    public const float Bottom = 142;

    private const float Width = 560;

    /// <summary>A little to the right, to leave room for the goblin's own numbers.</summary>
    private const float Middle = 60;

    private const float Pad = 24;
    private const float MapTop = 62;
    private const float MapHeight = 30;

    private readonly GameData _data = null!;
    private readonly HeadlessRaid _raid = null!;
    private readonly double _start;

    public RaidPanel()
    {
    }

    public RaidPanel(GameData data, HeadlessRaid raid)
    {
        _data = data;
        _raid = raid;
        _start = new RaidRules(data.Tuning).StartMorale;
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.CenterTop);
        (OffsetLeft, OffsetRight, OffsetTop, OffsetBottom) = (Middle - (Width / 2), Middle + (Width / 2), 8, Bottom);
    }

    /// <summary>What the raiders are up to, in a few words.</summary>
    public static string Doing(RaiderSquad raiders) => raiders.Activity switch
    {
        HeroState.PANIC => "running away!",
        HeroState.EXTRACT => "on their way out",
        HeroState.BREAK_IN => "looking for your hoard",
        HeroState.LOOT when raiders.DoorBroken => "robbing your hoard!",
        HeroState.LOOT => raiders.ChestsOpened ? "taking the bait" : "opening the chests",
        _ => raiders.DoorBroken ? "in your hoard!" : "coming in",
    };

    public override void _Draw()
    {
        DrawStyleBox(_data.Skin.Frame("ui.panel.slim"), new Rect2(Vector2.Zero, Size));
        var raiders = _raid.Play.Raiders;
        Words(new Vector2(Pad, 28), $"Raiders: {Doing(raiders)}", Look.Ivory, 16);
        var bar = new Rect2(Size.X - Pad - 170, 13, 170, Skin.BarHeight);
        Words(new Vector2(bar.Position.X - 56, 28), "Morale", Look.Bone, 14);
        _data.Skin.DrawBar(this, bar, "ui.bar.health", _raid.Play.Fight.Morale / _start);

        foreach (var (zone, from, to) in Burrow.Columns)
        {
            var room = new Rect2(X(from * WorldPoint.TileM), MapTop, X((to + 1) * WorldPoint.TileM) - X(from * WorldPoint.TileM), MapHeight);
            var isTheirs = zone == RaidZone.TRUE_HOARD && raiders.DoorBroken;
            DrawRect(room, isTheirs ? Look.Red.Darkened(0.4f) : Look.Slate.Darkened(0.35f));
            DrawRect(room, Look.SlateLight, false, 1);
            Centered(new Vector2(room.GetCenter().X, MapTop - 6), zone switch
            {
                RaidZone.MUD_CHUTE => "Chute", RaidZone.FALSE_VAULT => "Decoy vault", _ => "Your hoard",
            }, Look.Bone);
        }

        // The way from the chute to the vault, and the hidden door.
        var middle = MapTop + (MapHeight / 2);
        var columns = Burrow.Columns;
        DrawLine(new Vector2(X((columns[0].To + 1) * WorldPoint.TileM), middle), new Vector2(X(columns[1].From * WorldPoint.TileM), middle), Look.SlateLight, 6);
        if (raiders.DoorBroken)
        {
            DrawLine(new Vector2(X((columns[1].To + 1) * WorldPoint.TileM), middle), new Vector2(X(columns[2].From * WorldPoint.TileM), middle), Look.Red, 6);
        }

        foreach (var place in _raid.Play.Places)
        {
            var trap = _raid.Play.Fight.Traps[place.Index];
            var at = new Vector2(X(place.At.X), MapTop + MapHeight + 9);
            Vector2[] mark = [at + new Vector2(0, -8), at + new Vector2(8, 4), at + new Vector2(-8, 4)];
            if (trap is null)
            {
                DrawPolyline([.. mark, mark[0]], Look.SlateLight, 1.5f);
            }
            else
            {
                DrawColoredPolygon(mark, Look.Amber);
            }

            if (trap is not null)
            {
                Centered(at + new Vector2(0, 17), TrapText.Word(trap.Kind), Look.Amber);
            }
        }

        foreach (var (hero, index) in raiders.Heroes.Select((hero, index) => (hero, index)).Where(entry => !entry.hero.Gone && !entry.hero.Fallen))
        {
            Dot(hero.Position, middle - 8 + (index * 5.5f), Look.Red.Lightened(0.35f), _raid.Play.HoldsLoot(hero));
        }

        if (!_raid.Play.GoblinIsOut)
        {
            Dot(_raid.Play.Goblin.Position, MapTop - 1, Look.Goblin.Lightened(0.3f), false);
        }
    }

    private void Dot(WorldPoint who, float y, Color color, bool hasLoot)
    {
        var at = new Vector2(X(who.X), y);
        DrawCircle(at, 6, Look.Ink);
        DrawCircle(at, 4.5f, hasLoot ? Look.Gold : color);
    }

    /// <summary>Where something at this depth of the burrow is on the panel.</summary>
    private float X(double metres)
    {
        var length = (Burrow.Columns[^1].To + 1) * WorldPoint.TileM;
        return Pad + ((Size.X - (Pad * 2)) * (float)(metres / length));
    }

    private void Centered(Vector2 at, string words, Color color)
    {
        var from = at - new Vector2(70, 0);
        DrawStringOutline(ThemeDB.FallbackFont, from, words, HorizontalAlignment.Center, 140, 12, 4, Look.Ink);
        DrawString(ThemeDB.FallbackFont, from, words, HorizontalAlignment.Center, 140, 12, color);
    }

    private void Words(Vector2 at, string words, Color color, int size)
    {
        DrawStringOutline(ThemeDB.FallbackFont, at, words, fontSize: size, size: 5, modulate: Look.Ink);
        DrawString(ThemeDB.FallbackFont, at, words, fontSize: size, modulate: color);
    }
}
