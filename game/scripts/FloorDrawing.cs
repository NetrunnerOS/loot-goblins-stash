using Godot;
using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;
using LGS.Headless;
using LGS.HeroAI;
using LGS.ProcGen;

namespace LGS.Game;

/// <summary>
/// Draws what the player knows of a floor. Floors and walls are painted, see <see cref="Stonework"/>. Who walks there
/// is still a plain shape. It reads the game and never changes it.
/// </summary>
public partial class FloorDrawing : Node2D
{
    private const float LegHeight = 5;

    /// <summary>How far the Wisp-Lantern's glow is drawn. Heroes notice it from anywhere they could see the goblin.</summary>
    private const double GlowM = 3;
    private const double BurstMilliseconds = 700;

    /// <summary>What is on the floor fades out during its last seconds.</summary>
    private const double FadeSeconds = 3;

    private static readonly Vector2 Up = new(0, -1);

    private readonly GameData _data = null!;
    private readonly HeadlessRun _run = null!;
    private readonly Stonework _stone = null!;
    private readonly GroundLayer _ground = null!;
    private readonly double _suspicious;
    private readonly float _dustM;
    private readonly Dictionary<object, Walker> _walkers = [];
    private readonly List<(string DefId, WorldPoint From, WorldPoint Aim, WorldPoint Lands, ulong Since)> _bursts = [];
    private RunFloor? _floor;
    private GoblinSight _sight = null!;
    private IReadOnlyList<BodyScent> _scents = [];

    /// <summary>How far time is between the last two steps, from 0 to 1.</summary>
    private float _between;

    public FloorDrawing()
    {
    }

    public FloorDrawing(GameData data, HeadlessRun run)
    {
        _data = data;
        _run = run;
        _suspicious = data.Tuning.Value("detection.suspicionThreshold");
        _dustM = (float)data.Tuning.Value("perk.dust.radiusM");
        _stone = new Stonework(data, run);
        AddChild(_stone);
        _ground = new GroundLayer(this);
        AddChild(_ground);
        AfterStep();
    }

    /// <summary>The loot that E picks up, which gets a frame.</summary>
    public string? Chosen { get; set; }

    /// <summary>Where the player aims, or null when there is nothing to throw.</summary>
    public WorldPoint? Aim { get; set; }

    public Vector2 GoblinAt => At(_run.Play.Goblin);

    public GoblinSight Sight => _sight;

    /// <summary>Call this after every step and action.</summary>
    public void AfterStep()
    {
        if (_floor != _run.Floor)
        {
            _floor = _run.Floor;
            _walkers.Clear();
            _bursts.Clear();
            _sight = new GoblinSight(_run.Play.Goblin, _run.Campaign.Run!, _floor, _data.Tuning);
        }
        else
        {
            _sight.Look();
        }

        _scents = _run.Play.Tricks.Bodies;
        _stone.Update(_sight);
        _ground.QueueRedraw();
    }

    /// <summary>Remembers where everyone went during a step, so that drawing can glide between steps.</summary>
    public void Moved()
    {
        WalkerOf(_run.Play.Goblin).Step(_run.Play.Goblin.Position);
        foreach (var hero in _run.Play.Squads.SelectMany(squad => squad.Heroes))
        {
            WalkerOf(hero).Step(hero.Position, hero.FacingDegrees);
        }

        foreach (var monster in _run.Play.Monsters)
        {
            WalkerOf(monster).Step(monster.Position);
        }
    }

    /// <param name="delta">Time since the last picture, in seconds.</param>
    public void Show(float between, double delta)
    {
        _between = between;
        foreach (var walker in _walkers.Values)
        {
            walker.Settle(delta);
        }

        QueueRedraw();
    }

    /// <summary>Shows for a moment that something was thrown which leaves nothing on the floor.</summary>
    public void Burst(string defId, WorldPoint from, WorldPoint aim, WorldPoint lands) =>
        _bursts.Add((defId, from, aim, lands, Time.GetTicksMsec()));

    public override void _Draw()
    {
        DrawNoise();
        DrawBursts();
        DrawAim();
        var things = new List<(float Depth, Action Draw)>();
        foreach (var loot in _sight.Loot)
        {
            var at = Look.MiddleOf(loot.Tile);
            things.Add((at.Y - 4, () => DrawLoot(loot, at)));
        }

        foreach (var exit in new[] { _floor!.Population.WayHome, _floor.Population.WayDown }.OfType<ExitSpot>())
        {
            if (_sight.Explored.Contains(exit.Tile))
            {
                var at = Look.MiddleOf(exit.Tile);
                things.Add((at.Y - 6, () => DrawExit(exit, at)));
            }
        }

        foreach (var (at, name) in _stone.HiddenDoors)
        {
            things.Add((at.Y, () => DrawWords(at, name, Look.Ivory)));
        }

        foreach (var barnaby in _floor.Population.Denizens.Where(denizen => denizen.Id == DenizenId.BARNABY))
        {
            if (_sight.Explored.Contains(barnaby.Tile))
            {
                var at = Look.MiddleOf(barnaby.Tile);
                things.Add((at.Y, () => DrawBody(at, Look.Gold, 34, 11, "Barnaby", Pose.Still)));
            }
        }

        foreach (var monster in _run.Play.Monsters.Where(monster => _sight.CanSee(monster.Position)))
        {
            var at = At(monster);
            things.Add((at.Y, () => DrawMonster(monster, at)));
        }

        foreach (var squad in _run.Play.Squads)
        {
            foreach (var hero in squad.Heroes.Where(hero => !hero.Gone && _sight.CanSee(hero.Position)))
            {
                var at = At(hero);
                things.Add((hero.Fallen ? at.Y - 8 : at.Y, () => DrawHero(squad, hero, at)));
            }
        }

        things.Add((GoblinAt.Y, DrawGoblin));
        foreach (var (_, draw) in things.OrderBy(thing => thing.Depth))
        {
            draw();
        }

        foreach (var cloud in _run.Play.Supplies.Hazards.Where(hazard => hazard.Kind is HazardKind.SMOKE or HazardKind.STENCH))
        {
            DrawCloud(cloud);
        }

        // On top of everything, because walls do not stop a smell.
        foreach (var scent in _scents)
        {
            DrawScent(scent);
        }
    }

    private Walker WalkerOf(object who)
    {
        if (!_walkers.TryGetValue(who, out var walker))
        {
            walker = who switch
            {
                Hero hero => new Walker(hero.Position, hero.FacingDegrees),
                Monster monster => new Walker(monster.Position),
                _ => new Walker(_run.Play.Goblin.Position),
            };
            _walkers[who] = walker;
        }

        return walker;
    }

    private Vector2 At(object who) => WalkerOf(who).At(_between);

    private Pose PoseOf(object who) => WalkerOf(who).PoseAt(_between);

    private void DrawNoise()
    {
        var radius = (float)_run.Play.Goblin.Presence.NoiseRadiusM;
        if (radius <= 0)
        {
            return;
        }

        var circle = Circle(GoblinAt, radius);
        DrawColoredPolygon(circle[..^1], new Color(Look.Amber, 0.05f));
        DrawPolyline(circle, new Color(Look.Amber, 0.7f), 2);
    }

    /// <summary>A circle on the floor, seen at an angle. It ends where it starts.</summary>
    private static Vector2[] Circle(Vector2 middle, float radiusM)
    {
        var points = new Vector2[65];
        for (var i = 0; i < points.Length; i++)
        {
            var (sin, cos) = Math.SinCos(Math.Tau * i / (points.Length - 1));
            points[i] = middle + Look.ToScreen(new WorldPoint(cos * radiusM, sin * radiusM));
        }

        return points;
    }

    private void DrawAim()
    {
        if (Aim is not { } aim)
        {
            return;
        }

        var goblin = _run.Play.Goblin;
        var color = goblin.UseSeconds > 0 ? Look.SlateLight : Look.Amber;
        var spot = Look.ToScreen(_run.Play.Supplies.LandingSpot(aim));
        DrawPolyline(Circle(spot, 0.45f), new Color(color, 0.9f), 2);
        DrawCircle(spot, 2, color);
    }

    private void DrawBursts()
    {
        var now = Time.GetTicksMsec();
        _bursts.RemoveAll(burst => now - burst.Since > BurstMilliseconds);
        foreach (var (defId, from, aim, lands, since) in _bursts)
        {
            var left = 1 - (float)((now - since) / BurstMilliseconds);
            switch (defId)
            {
                case SupplyIds.FlashEgg:
                    var cone = _data.Tuning.Value("use.flash.coneDegrees");
                    DrawColoredPolygon(
                        Shape(from, _data.Tuning.Value("use.flash.rangeM"), from.DirectionTo(aim) - (cone / 2), cone),
                        new Color(Look.Ivory, 0.8f * left));
                    break;
                case SupplyIds.DecoyCracker:
                    DrawCircle(Look.ToScreen(lands), 9 * left, Look.Gold);
                    DrawPolyline(
                        Circle(Look.ToScreen(lands), (float)_data.Tuning.Value("use.decoy.noiseM") * (1 - left)), new Color(Look.Amber, left), 3);
                    break;
                case SupplyIds.HolyWater:
                    DrawColoredPolygon(Shape(lands, _data.Tuning.Value("use.holy.radiusM")), new Color(Look.Steel, 0.7f * left));
                    break;
                case SupplyIds.LockAcid:
                    DrawColoredPolygon(Shape(lands, _data.Tuning.Value("use.acid.radiusM")), new Color(Look.Green, 0.7f * left));
                    break;
                case TreasureIds.GoldTeeth:
                    DrawTeeth(Look.ToScreen(lands), 34 * (1 - left), left);
                    break;
                case TreasureIds.Runehammer:
                    DrawColoredPolygon(Shape(from, _data.Tuning.Value("use.slam.radiusM")), new Color(Look.Bone, 0.6f * left));
                    DrawPolyline(
                        Circle(Look.ToScreen(from), (float)_data.Tuning.Value("use.slam.noiseM") * (1 - left)), new Color(Look.Amber, left), 3);
                    break;
                case SupplyIds.EffigyHex:
                    DrawPolyline(Circle(Look.ToScreen(from), 6 * (1 - left)), new Color(Look.Violet, left), 5);
                    break;
            }
        }
    }

    private void DrawTeeth(Vector2 middle, float spread, float strength)
    {
        for (var i = 0; i < 7; i++)
        {
            var (sin, cos) = MathF.SinCos(i * 2.4f);
            var at = middle + new Vector2(cos * spread * (0.5f + (0.07f * i)), sin * spread * 0.5f);
            DrawCircle(at, 3, new Color(Look.Ink, strength));
            DrawCircle(at, 2, new Color(Look.Gold, strength));
        }
    }

    /// <summary>Puffs that drift a little, inside the space that the cloud fills.</summary>
    private void DrawCloud(FloorHazard cloud)
    {
        var smoke = cloud.Kind == HazardKind.SMOKE;
        var color = smoke ? Look.SlateLight : Look.Green.Darkened(0.2f);
        var shape = Shape(cloud.At, _run.Play.Supplies.RadiusM(cloud.Kind));
        var strength = Strength(cloud) * (smoke ? 0.55f : 0.22f);
        DrawColoredPolygon(shape, new Color(color, strength));
        var middle = Look.ToScreen(cloud.At);
        var time = Time.GetTicksMsec() / 1000f;
        for (var i = 0; i < shape.Length - 1; i += 4)
        {
            var share = 0.35f + (0.45f * ((i * 7 % 13) / 13f));
            var puff = middle.Lerp(shape[i], share) + new Vector2(4 * MathF.Sin(time + i), -8 - (4 * MathF.Cos(time + (i * 2))));
            DrawEllipse(puff, 26, 15, new Color(color.Lightened(0.1f), strength * 0.6f));
        }
    }

    private static float Strength(FloorHazard hazard) =>
        hazard.SecondsLeft is { } left ? (float)Math.Min(1, left / FadeSeconds) : 1;

    /// <summary>The floor around a spot that something reaches before it meets a wall. It ends where it starts.</summary>
    private Vector2[] Shape(WorldPoint middle, double radiusM, double fromDegrees = 0, double degrees = 360)
    {
        var map = _run.Play.Goblin.Map;
        var points = Enumerable.Range(0, 65).Select(i =>
        {
            var (sin, cos) = Math.SinCos((fromDegrees + (degrees * i / 64)) * Math.PI / 180);
            var reach = radiusM;
            while (reach > 0.1 && !map.CanSee(middle, At(reach)))
            {
                reach -= 0.1;
            }

            return Look.ToScreen(At(Math.Max(reach, 0.1)));

            WorldPoint At(double metres) => new(middle.X + (cos * metres), middle.Y + (sin * metres));
        });
        return degrees < 360 ? [Look.ToScreen(middle), .. points] : [.. points.SkipLast(1)];
    }

    /// <summary>Wisps over a body, in the colour of the best loot beside it.</summary>
    private void DrawScent(BodyScent scent)
    {
        var at = Look.MiddleOf(scent.Tile);
        var color = scent.Best switch
        {
            null => Look.SlateLight,
            ItemTier.T2 => Look.Green,
            ItemTier.T3 => Look.Violet,
            ItemTier.T4 => Look.Amber,
            ItemTier.CURSED => Look.Red,
            _ => Look.Ivory,
        };
        DrawEllipse(at, 9, 5, new Color(color, 0.6f));
        for (var wisp = -1; wisp <= 1; wisp++)
        {
            var points = new Vector2[9];
            for (var i = 0; i < points.Length; i++)
            {
                points[i] = at + new Vector2((wisp * 8) + (3 * MathF.Sin((i * 0.9f) + wisp)), -8 - (i * 3));
            }

            DrawPolyline(points, new Color(Look.Ink, 0.7f), 5);
            DrawPolyline(points, color, 2.5f);
        }
    }

    private void DrawGoblin()
    {
        var goblin = _run.Play.Goblin;
        var big = _run.Goblin == GoblinVariantId.HOBGOBLIN;
        if (goblin.PlayingDead)
        {
            // Flat on the back, ears and all.
            var skin = big ? Look.Hobgoblin : Look.Goblin;
            DrawEllipse(GoblinAt, big ? 24 : 19, big ? 10 : 8, skin.Darkened(0.25f));
            var face = GoblinAt + new Vector2(big ? 24 : 19, -3);
            DrawLine(face + new Vector2(-3, -9), face + new Vector2(3, 9), skin, 4);
            DrawCircle(face, big ? 9 : 7, skin.Lightened(0.15f));
            return;
        }

        if (goblin.Glows)
        {
            DrawColoredPolygon(Shape(goblin.Position, GlowM), new Color(Look.Gold, 0.07f));
            DrawColoredPolygon(Shape(goblin.Position, GlowM / 2), new Color(Look.Gold, 0.09f));
        }

        var food = _run.Campaign.Run!.Food;
        var color = new Color(big ? Look.Hobgoblin : Look.Goblin, food.ShadowSeconds > 0 ? 0.35f : 1);
        var height = (big ? 40 : 28) * (goblin.Crouched ? 0.65f : 1);
        var pose = PoseOf(goblin);
        DrawBody(GoblinAt, color, height, big ? 14 : 10, null, pose);

        // Ears, so that nobody takes it for a hero.
        var head = GoblinAt + (Up * height) + pose.Head;
        var ear = big ? 16 : 13;
        DrawLine(head, head + new Vector2(-ear, -4), color, 4);
        DrawLine(head, head + new Vector2(ear, -4), color, 4);
        if (food.HealthLeft > 0)
        {
            DrawPicture("fx.actor.healing", GoblinAt - new Vector2(0, height / 2), 44);
        }

        if (food.HasteSeconds > 0)
        {
            DrawPicture("fx.marker.haste", head + new Vector2(22, -10), 22);
        }

        if (goblin.Task is not null)
        {
            DrawBar(head + new Vector2(0, -18), (float)goblin.TaskProgress, Look.Green);
        }
    }

    private void DrawHero(HeroSquad squad, Hero hero, Vector2 at)
    {
        var color = hero.Def.Id switch
        {
            HeroClassId.VANGUARD => Look.Steel,
            HeroClassId.ROGUE => Look.SlateLight,
            HeroClassId.MAGE => Look.Violet,
            _ => Look.Ivory,
        };
        if (hero.Fallen)
        {
            DrawEllipse(at, 20, 9, color.Darkened(0.4f));
            DrawWords(at + new Vector2(0, -14), $"Fallen {hero.Def.DisplayName}", Look.Bone);
            return;
        }

        var facing = WalkerOf(hero).FacingAt(_between) * Math.PI / 180;
        DrawLine(at, at + (Look.ToScreen(new WorldPoint(Math.Cos(facing), Math.Sin(facing))) * 1.2f), color, 4);
        DrawBody(at, hero.Raging ? color.Lerp(Look.Red, 0.7f) : color, 44, 11, hero.Def.DisplayName, PoseOf(hero));
        if (hero.Def.CarriesLight && !hero.LightOut && !hero.Blinded)
        {
            DrawCircle(at + new Vector2(16, -34), 9, new Color(Look.Amber, 0.35f));
            DrawCircle(at + new Vector2(16, -34), 4, Look.Gold);
        }

        if (hero.Staggered)
        {
            DrawPicture("fx.actor.stunned", at + new Vector2(0, -44), 40);
        }

        if (hero.Blinded)
        {
            DrawPicture("fx.actor.blinded", at + new Vector2(0, -44), 40);
        }

        if (hero.Stuck)
        {
            DrawPicture("fx.actor.tarred", at + new Vector2(0, -8), 40);
        }

        if (hero.SlowSeconds > 0)
        {
            DrawEllipse(at, 17, 8, new Color(Look.Bone, 0.6f));
        }

        if (hero.Baited)
        {
            DrawTeeth(at, 24, 1);
        }

        var top = at + new Vector2(0, -70);
        if (hero.Meter > 0)
        {
            DrawBar(top, (float)hero.Meter / 100, hero.Meter >= _suspicious ? Look.Red : Look.Amber);
        }

        var state = squad.StateOf(hero);
        var mark = state switch
        {
            HeroState.GOBLIN_HUNT => "fx.marker.hunting",
            HeroState.PANIC => "fx.marker.morale-broken",
            HeroState.INVESTIGATE => "fx.marker.suspicious",
            _ => hero.Meter >= _suspicious ? "fx.marker.suspicious" : null,
        };
        if (mark is not null)
        {
            DrawPicture(mark, top + new Vector2(0, -20), 32);
        }
    }

    private void DrawMonster(Monster monster, Vector2 at)
    {
        if (monster.Mood == MonsterMood.BEATEN)
        {
            DrawEllipse(at, 18, 8, Look.BurlapDark);
            return;
        }

        if (monster.Mood == MonsterMood.ASLEEP)
        {
            DrawEllipse(at, 26, 11, Look.Hobgoblin.Darkened(0.25f));
            DrawEllipse(at + new Vector2(0, -4), 20, 8, Look.Hobgoblin);
            DrawWords(at + new Vector2(0, -22), $"{monster.Def.DisplayName}, asleep", Look.Bone);
            return;
        }

        var angry = monster.Mood == MonsterMood.ANGRY;
        DrawBody(at, angry ? Look.Red : Look.Hobgoblin, 38, 15, monster.Def.DisplayName, PoseOf(monster));
        if (monster.Stunned)
        {
            DrawPicture("fx.actor.stunned", at + new Vector2(0, -38), 40);
        }

        var mark = angry ? "fx.marker.hunting" : monster.Bribed ? "fx.marker.bribed" : null;
        if (mark is not null)
        {
            DrawPicture(mark, at + new Vector2(0, -78), 32);
        }
    }

    private void DrawLoot(LootOnFloor loot, Vector2 at)
    {
        var def = _data.Def(loot.Item);
        var (atlas, region) = _data.Picture($"item.icon.{def.Id}");
        var scale = Math.Min(1, 40 / Math.Max(region.Size.X, region.Size.Y));
        var size = region.Size * scale;
        DrawEllipse(at, 14, 6, new Color(Look.Ink, 0.5f));
        var dim = _sight.InSight.Contains(loot.Tile) ? Colors.White : new Color(1, 1, 1, 0.5f);
        DrawTextureRectRegion(atlas, new Rect2(at - new Vector2(size.X / 2, size.Y - 4), size), region, dim);
        if (_data.IsCursed(loot.Item))
        {
            DrawPicture("fx.marker.cursed", at + new Vector2(14, -34), 20);
        }

        if (loot.Item.InstanceId == Chosen)
        {
            DrawRect(new Rect2(at - new Vector2((size.X / 2) + 4, size.Y), size + new Vector2(8, 8)), Look.Amber, false, 2);
        }
    }

    private void DrawExit(ExitSpot exit, Vector2 at)
    {
        if (exit == _floor!.Population.WayDown)
        {
            DrawWords(at + new Vector2(0, -20), "Stairs down", Look.Ivory);
            return;
        }

        var here = _run.Play.Goblin.DumbwaiterHere;
        var (atlas, region) = _data.Picture(here ? "env.prop.dumbwaiter-here" : "env.prop.dumbwaiter");
        var dim = _sight.InSight.Contains(exit.Tile) ? Colors.White : Stonework.OutOfSight;
        DrawTextureRectRegion(atlas, new Rect2(at - new Vector2(region.Size.X / 2, 88), region.Size), region, dim);
        DrawWords(at + new Vector2(0, -92), here ? "Dumbwaiter is here" : "Dumbwaiter", Look.Ivory);
    }

    /// <summary>A rounded post with a head on top and two feet that step out from under it.</summary>
    private void DrawBody(Vector2 feet, Color color, float height, float halfWidth, string? name, Pose pose)
    {
        DrawEllipse(feet, halfWidth + 4, (halfWidth + 4) / 2, new Color(Look.Ink, 0.6f));
        foreach (var foot in new[] { pose.LeftFoot, pose.RightFoot })
        {
            DrawEllipse(feet + (foot * halfWidth), halfWidth * 0.45f, halfWidth * 0.3f, color.Darkened(0.5f));
        }

        height -= LegHeight;

        // The body rides on the feet, and the head runs ahead of it.
        feet += Up * LegHeight;
        var bottom = feet + pose.Body;
        var shoulders = bottom + (Up * height * 0.7f);
        DrawRect(new Rect2(shoulders - new Vector2(halfWidth, 0), halfWidth * 2, height * 0.7f), color.Darkened(0.25f));
        DrawEllipse(bottom, halfWidth, halfWidth / 2, color.Darkened(0.25f));
        DrawEllipse(shoulders, halfWidth, halfWidth / 2, color);
        DrawCircle(feet + (Up * height) + pose.Head, halfWidth * 0.75f, color.Lightened(0.15f));
        if (name is not null)
        {
            DrawWords(feet + new Vector2(0, -height - 14), name, Look.Ivory);
        }
    }

    private void DrawEllipse(Vector2 middle, float halfWidth, float halfHeight, Color color)
    {
        DrawSetTransform(middle, 0, new Vector2(1, halfHeight / halfWidth));
        DrawCircle(Vector2.Zero, halfWidth, color);
        DrawSetTransform(Vector2.Zero);
    }

    private void DrawBar(Vector2 middle, float share, Color color)
    {
        var frame = new Rect2(middle - new Vector2(20, 3), 40, 6);
        DrawRect(frame, Look.Ink);
        DrawRect(frame with { Size = new Vector2(40 * Math.Clamp(share, 0, 1), 6) }, color);
    }

    private void DrawPicture(string key, Vector2 middle, float size)
    {
        var (atlas, region) = _data.Picture(key);
        DrawTextureRectRegion(atlas, new Rect2(middle - new Vector2(size / 2, size / 2), size, size), region);
    }

    private void DrawWords(Vector2 middle, string words, Color color)
    {
        var at = middle - new Vector2(100, 0);
        DrawStringOutline(ThemeDB.FallbackFont, at, words, HorizontalAlignment.Center, 200, 12, 4, Look.Ink);
        DrawString(ThemeDB.FallbackFont, at, words, HorizontalAlignment.Center, 200, 12, color);
    }

    /// <summary>What was spilled, set or marked on the floor. It only changes after a step, so it is drawn apart from what moves.</summary>
    private sealed partial class GroundLayer : Node2D
    {
        private readonly FloorDrawing _owner = null!;

        public GroundLayer()
        {
        }

        public GroundLayer(FloorDrawing owner)
        {
            _owner = owner;
            ShowBehindParent = true;
        }

        public override void _Draw()
        {
            foreach (var dust in _owner._run.Play.Tricks.Dust)
            {
                DrawColoredPolygon(Circle(Look.ToScreen(dust.At), _owner._dustM)[..^1], new Color(Look.Bone, 0.55f));
            }

            foreach (var hazard in _owner._run.Play.Supplies.Hazards)
            {
                DrawHazard(hazard);
            }

            var marks = _owner._run.Play.Supplies.Marks;
            for (var i = 0; i < marks.Count; i++)
            {
                // The arrow points at the newest one, which is the brightest.
                var (at, color) = (Look.ToScreen(marks[i]), new Color(Look.Ivory, i == marks.Count - 1 ? 0.95f : 0.5f));
                DrawLine(at + new Vector2(-14, -7), at + new Vector2(14, 7), color, 4);
                DrawLine(at + new Vector2(-14, 7), at + new Vector2(14, -7), color, 4);
            }

            foreach (var trap in _owner._run.Play.Traps)
            {
                DrawCircle(Look.ToScreen(trap), 6, Look.Red);
            }
        }

        /// <summary>Puddles and wires. Clouds hang in the air, so they are drawn over everyone.</summary>
        private void DrawHazard(FloorHazard hazard)
        {
            var radius = _owner._run.Play.Supplies.RadiusM(hazard.Kind);
            switch (hazard.Kind)
            {
                case HazardKind.GREASE:
                    DrawColoredPolygon(_owner.Shape(hazard.At, radius), new Color(Look.Gold, 0.4f * Strength(hazard)));
                    break;
                case HazardKind.TAR:
                    DrawColoredPolygon(_owner.Shape(hazard.At, radius), new Color(Look.Ink, 0.85f * Strength(hazard)));
                    break;
                case HazardKind.WIRE:
                    var (left, right) = (
                        Look.ToScreen(hazard.At with { X = hazard.At.X - (radius / 2), Y = hazard.At.Y + (radius / 2) }),
                        Look.ToScreen(hazard.At with { X = hazard.At.X + (radius / 2), Y = hazard.At.Y - (radius / 2) }));
                    DrawPolyline(Circle(Look.ToScreen(hazard.At), (float)radius), new Color(Look.Steel, 0.35f), 1);
                    DrawLine(left + new Vector2(0, -5), right + new Vector2(0, -5), Look.Steel, 2);
                    DrawLine(left, left + new Vector2(0, -9), Look.Oak, 4);
                    DrawLine(right, right + new Vector2(0, -9), Look.Oak, 4);
                    break;
            }
        }
    }
}
