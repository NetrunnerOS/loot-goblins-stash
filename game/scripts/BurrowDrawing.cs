using Godot;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;
using LGS.Headless;
using LGS.HeroAI;
using LGS.ProcGen;
using LGS.StashRaid;

namespace LGS.Game;

/// <summary>Draws the goblin's burrow during a raid: traps and their ropes, decoy chests, and the hoard.</summary>
public partial class BurrowDrawing : FloorDrawing
{
    private const float RopeLength = 52;

    /// <summary>The hoard shows the most valuable things, and no more than fit.</summary>
    private const int MostShown = 25;

    private readonly HeadlessRaid _raid = null!;
    private readonly float _trapM;
    private readonly GridPoint[] _shelves = [];

    public BurrowDrawing()
    {
    }

    public BurrowDrawing(GameData data, HeadlessRaid raid)
        : base(data, raid)
    {
        _raid = raid;
        _trapM = (float)data.Tuning.Value("raid.trap.radiusM");
        _shelves = [.. raid.Floor.Dungeon.Dens[0].Floor
            .Where(tile => tile.X % 2 == 0 && tile.Y % 2 == 0).OrderBy(tile => tile.X + tile.Y).ThenBy(tile => tile.X)];
    }

    protected override IEnumerable<ExitSpot> Exits => [];

    protected override GoblinSight NewSight(RunFloor floor) =>
        new(Stage.Play.Goblin, Stage.Trip!, floor, Data.Tuning, watchesAll: true);

    protected override void DrawOnGround(Node2D ground)
    {
        foreach (var place in _raid.Play.Places)
        {
            var trap = _raid.Play.Fight.Traps[place.Index];
            var ring = Circle(Look.ToScreen(place.At), _trapM);
            var color = trap is null ? Look.SlateLight : Look.Amber;
            var caught = trap is null ? 0 : _raid.Play.InTrap(place).Count;
            ground.DrawColoredPolygon(ring[..^1], new Color(color, trap is null ? 0.06f : 0.12f + (0.1f * caught)));
            ground.DrawPolyline(ring, new Color(color, trap is null ? 0.4f : 0.9f), caught > 0 ? 4 : 2);
            if (trap is not null && RaidRules.HasRope(trap.Kind))
            {
                ground.DrawDashedLine(
                    Look.MiddleOf(place.Rope), Look.ToScreen(place.At), new Color(Look.Amber, 0.5f), 2, 8);
            }
        }
    }

    protected override IEnumerable<(float Depth, Action Draw)> MoreThings()
    {
        foreach (var place in _raid.Play.Places)
        {
            // Names lie on the floor, so that nobody hides behind them.
            var trap = _raid.Play.Fight.Traps[place.Index];
            var at = Look.ToScreen(place.At);
            yield return (float.MinValue, () => DrawWords(
                at + new Vector2(0, 5), trap is null ? "no trap" : TrapText.Name(trap.Kind), trap is null ? Look.Steel : Look.Amber));
            var rope = Look.MiddleOf(place.Rope);
            yield return (rope.Y - 1, () => DrawRope(rope, trap, place == _raid.Play.AtRope));
        }

        foreach (var chest in Burrow.Chests)
        {
            var at = Look.ToScreen(chest);
            yield return (at.Y - 2, () => DrawChest(at, Look.Oak, 1));
        }

        var hoard = _raid.Campaign.Stash.Where(item => !_raid.Raid.Locked.Contains(item.InstanceId))
            .OrderByDescending(Data.Worth).Take(MostShown);
        foreach (var (item, tile) in hoard.Zip(_shelves))
        {
            var at = Look.MiddleOf(tile);
            yield return (at.Y - 4, () => DrawItem(item, at));
        }

        if (_raid.Raid.Locked.Count > 0 || _raid.Raid.LockedGold > 0)
        {
            var at = Look.MiddleOf(_shelves[^1] with { X = _shelves[^1].X + 1 });
            yield return (at.Y, () =>
            {
                DrawChest(at, Look.SlateLight, 1.3f);
                DrawWords(at + new Vector2(0, -34), "Lockbox", Look.Ivory);
            });
        }
    }

    /// <summary>A bag on the back of a raider who carries loot.</summary>
    protected override void DrawMore(Hero hero, Vector2 feet)
    {
        if (_raid.Play.HoldsLoot(hero))
        {
            DrawCircle(feet + new Vector2(-13, -26), 10, Look.BurlapDark);
            DrawCircle(feet + new Vector2(-13, -27), 8, Look.Burlap);
            DrawCircle(feet + new Vector2(-13, -36), 3, Look.Gold);
        }
    }

    private void DrawRope(Vector2 at, RaidTrap? trap, bool isInReach)
    {
        var ready = trap is not null && RaidRules.HasRope(trap.Kind);
        var color = ready ? Look.Amber : Look.Steel.Darkened(0.2f);
        var top = at + new Vector2(0, -RopeLength - 14);
        var handle = at + new Vector2(0, ready ? -26 : -RopeLength);
        DrawLine(top, handle, Look.Ink, 6);
        DrawLine(top, handle, ready ? Look.Burlap.Lightened(0.2f) : color, 3);
        DrawCircle(top, 5, Look.Slate);
        DrawCircle(handle, isInReach ? 9 : 7, Look.Ink);
        DrawCircle(handle, isInReach ? 7 : 5, isInReach ? color.Lightened(0.3f) : color);
    }

    private void DrawChest(Vector2 at, Color color, float scale)
    {
        var size = new Vector2(30, 18) * scale;
        DrawEllipse(at, size.X * 0.6f, size.Y * 0.4f, new Color(Look.Ink, 0.5f));
        var box = new Rect2(at - new Vector2(size.X / 2, size.Y), size);
        DrawRect(box, color);
        DrawRect(box with { Size = new Vector2(size.X, size.Y * 0.4f) }, color.Lightened(0.15f));
        DrawRect(box, Look.Ink, false, 2);
        DrawRect(new Rect2(box.GetCenter() - new Vector2(3, 3), new Vector2(6, 7)), Look.Gold);
    }

    private void DrawItem(ItemInstance item, Vector2 at)
    {
        var (atlas, region) = Data.Picture($"item.icon.{item.DefId}");
        var size = region.Size * Math.Min(1, 36 / Math.Max(region.Size.X, region.Size.Y));
        DrawEllipse(at, 13, 5, new Color(Look.Ink, 0.5f));
        DrawTextureRectRegion(atlas, new Rect2(at - new Vector2(size.X / 2, size.Y - 4), size), region);
    }
}
