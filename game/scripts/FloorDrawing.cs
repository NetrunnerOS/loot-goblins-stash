using Godot;
using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;
using LGS.Headless;
using LGS.HeroAI;
using LGS.ProcGen;

namespace LGS.Game;

/// <summary>Draws what the player knows of a floor, in plain shapes. It reads the game and never changes it.</summary>
public partial class FloorDrawing : Node2D
{
    private const float WallHeight = 26;
    private const float LegHeight = 5;

    /// <summary>How far the Wisp-Lantern's glow is drawn. Heroes notice it from anywhere they could see the goblin.</summary>
    private const double GlowM = 3;
    private const double BurstMilliseconds = 700;

    /// <summary>How big what the Hobgoblin holds is drawn at most, in pixels.</summary>
    private const float HeldSize = 28;

    /// <summary>What is on the floor fades out during its last seconds.</summary>
    private const double FadeSeconds = 3;

    private static readonly Vector2 Up = new(0, -1);

    private readonly GameData _data = null!;
    private readonly HeadlessStage _stage = null!;
    private readonly GroundLayer _ground = null!;
    private readonly double _suspicious;
    private readonly float _dustM;
    private readonly double _raiseSeconds;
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

    public FloorDrawing(GameData data, HeadlessStage stage)
    {
        _data = data;
        _stage = stage;
        _suspicious = data.Tuning.Value("detection.suspicionThreshold");
        _dustM = (float)data.Tuning.Value("perk.dust.radiusM");
        _raiseSeconds = data.Tuning.Value("parry.raiseSeconds");
        _ground = new GroundLayer(this);
        AddChild(_ground);
        AfterStep();
    }

    /// <summary>The loot that E picks up, which gets a frame.</summary>
    public string? Chosen { get; set; }

    /// <summary>Where the player aims, or null when there is nothing to throw.</summary>
    public WorldPoint? Aim { get; set; }

    protected GameData Data => _data;

    protected HeadlessStage Stage => _stage;

    /// <summary>The ways out, once the goblin has found them.</summary>
    protected virtual IEnumerable<ExitSpot> Exits => new[] { _floor!.Population.WayHome, _floor.Population.WayDown }.OfType<ExitSpot>();

    public Vector2 GoblinAt => At(_stage.Play.Goblin);

    public GoblinSight Sight => _sight;

    /// <summary>Call this after every step and action.</summary>
    public void AfterStep()
    {
        if (_floor != _stage.Floor)
        {
            _floor = _stage.Floor;
            _walkers.Clear();
            _bursts.Clear();
            _sight = NewSight(_floor);
        }
        else
        {
            _sight.Look();
        }

        _scents = _stage.Play.Tricks.Bodies;
        _ground.QueueRedraw();
    }

    /// <summary>What else stands on the floor, and how far down the screen its feet are.</summary>
    protected virtual IEnumerable<(float Depth, Action Draw)> MoreThings() => [];

    /// <summary>Draws on the floor itself, below everyone.</summary>
    protected virtual void DrawOnGround(Node2D ground)
    {
    }

    /// <summary>Draws what only this kind of place shows about a hero.</summary>
    protected virtual void DrawMore(Hero hero, Vector2 feet)
    {
    }

    /// <summary>This is also called while the picture is still being made.</summary>
    protected virtual GoblinSight NewSight(RunFloor floor) => new(_stage.Play.Goblin, _stage.Trip!, floor, _data.Tuning);

    /// <summary>Remembers where everyone went during a step, so that drawing can glide between steps.</summary>
    public void Moved()
    {
        WalkerOf(_stage.Play.Goblin).Step(_stage.Play.Goblin.Position);
        foreach (var hero in _stage.Play.Squads.SelectMany(squad => squad.Heroes))
        {
            WalkerOf(hero).Step(hero.Position, hero.FacingDegrees);
        }

        foreach (var monster in _stage.Play.Monsters)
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

        if (_floor!.Contents.Cogs is { } cogs && !_stage.Trip!.Taken.Contains(cogs.Id) && _sight.Explored.Contains(cogs.Tile))
        {
            var at = Look.MiddleOf(cogs.Tile);
            things.Add((at.Y - 4, () => DrawCogs(cogs, at)));
        }

        foreach (var exit in Exits)
        {
            if (_sight.Explored.Contains(exit.Tile))
            {
                var at = Look.MiddleOf(exit.Tile);
                things.Add((at.Y - 6, () => DrawExit(exit, at)));
            }
        }

        foreach (var barnaby in _floor.Population.Denizens.Where(denizen => denizen.Id == DenizenId.BARNABY))
        {
            if (_sight.Explored.Contains(barnaby.Tile))
            {
                var at = Look.MiddleOf(barnaby.Tile);
                things.Add((at.Y, () => DrawBody(at, Look.Gold, 34, 11, "Barnaby", Pose.Still)));
            }
        }

        foreach (var monster in _stage.Play.Monsters.Where(monster => _sight.CanSee(monster.Position)))
        {
            var at = At(monster);
            things.Add((at.Y, () => DrawMonster(monster, at)));
        }

        foreach (var squad in _stage.Play.Squads)
        {
            foreach (var hero in squad.Heroes.Where(hero => !hero.Gone && _sight.CanSee(hero.Position)))
            {
                var at = At(hero);
                things.Add((hero.Fallen || hero.KnockedOut ? at.Y - 8 : at.Y, () => DrawHero(squad, hero, at)));
            }
        }

        things.Add((GoblinAt.Y, DrawGoblin));
        things.AddRange(MoreThings());
        foreach (var (_, draw) in things.OrderBy(thing => thing.Depth))
        {
            draw();
        }

        foreach (var cloud in _stage.Play.Supplies.Hazards.Where(hazard => hazard.Kind is HazardKind.SMOKE or HazardKind.STENCH))
        {
            DrawCloud(cloud);
        }

        // In a brawl nobody may hide the blow that is coming.
        foreach (var hero in _stage.Play.Squads.SelectMany(squad => squad.Heroes))
        {
            if (hero is { RaiseSeconds: { } left, Gone: false } && _sight.CanSee(hero.Position))
            {
                DrawBlow(hero, At(hero), left);
            }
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
                _ => new Walker(_stage.Play.Goblin.Position),
            };
            _walkers[who] = walker;
        }

        return walker;
    }

    private Vector2 At(object who) => WalkerOf(who).At(_between);

    private Pose PoseOf(object who) => WalkerOf(who).PoseAt(_between);

    private void DrawNoise()
    {
        var radius = (float)_stage.Play.Goblin.Presence.NoiseRadiusM;
        if (radius <= 0)
        {
            return;
        }

        var circle = Circle(GoblinAt, radius);
        DrawColoredPolygon(circle[..^1], new Color(Look.Amber, 0.05f));
        DrawPolyline(circle, new Color(Look.Amber, 0.7f), 2);
    }

    /// <summary>A circle on the floor, seen at an angle. It ends where it starts.</summary>
    protected static Vector2[] Circle(Vector2 middle, float radiusM)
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

        var goblin = _stage.Play.Goblin;
        var color = goblin.UseSeconds > 0 ? Look.SlateLight : Look.Amber;
        var spot = Look.ToScreen(_stage.Play.Supplies.LandingSpot(aim));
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
        var shape = Shape(cloud.At, _stage.Play.Supplies.RadiusM(cloud.Kind));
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
        var map = _stage.Play.Goblin.Map;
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
        var goblin = _stage.Play.Goblin;
        var big = _stage.Goblin == GoblinVariantId.HOBGOBLIN;
        if (goblin.PlayingDead || _stage.Trip!.Hp == 0)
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

        var food = _stage.Trip.Food;
        var color = new Color(big ? Look.Hobgoblin : Look.Goblin, food.ShadowSeconds > 0 ? 0.35f : 1);
        var height = (big ? 40 : 28) * (goblin.Crouched ? 0.65f : 1);
        var pose = PoseOf(goblin);
        DrawBody(GoblinAt, color, height, big ? 14 : 10, null, pose);

        // Ears, so that nobody takes it for a hero.
        var head = GoblinAt + (Up * height) + pose.Head;
        var ear = big ? 16 : 13;
        DrawLine(head, head + new Vector2(-ear, -4), color, 4);
        DrawLine(head, head + new Vector2(ear, -4), color, 4);
        DrawHands(GoblinAt + pose.Body - new Vector2(0, height * 0.35f), color.A);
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

    /// <summary>What the Hobgoblin holds, and an arc in front of him while he wards off a blow.</summary>
    private void DrawHands(Vector2 middle, float strength)
    {
        foreach (var item in _stage.Trip!.Sack.Held)
        {
            var side = item.Area == SackArea.WEAPON_HAND ? -1 : 1;
            DrawIcon(item.Def.Id, middle + new Vector2(side * 18, HeldSize / 2), HeldSize, new Color(1, 1, 1, strength));
        }

        if (_stage.Play.Moves.Parrying)
        {
            DrawArc(middle, 30, -Mathf.Pi, 0, 24, Look.Ink, 7);
            DrawArc(middle, 30, -Mathf.Pi, 0, 24, Look.Gold, 4);
        }
    }

    /// <summary>A blow on its way down. It is gold while the goblin could ward it off now.</summary>
    private void DrawBlow(Hero hero, Vector2 at, double left)
    {
        var moves = _stage.Play.Moves;
        var now = moves.IsInTime(hero) && moves.Check().Result == StrikeResult.PARRY;
        var color = now ? Look.Gold : Look.Steel;
        var up = 1 - (float)Math.Clamp(left / _raiseSeconds, 0, 1);
        var grip = at + new Vector2(14, -34);
        if (hero.Def.Id == HeroClassId.MAGE)
        {
            var bolt = grip + new Vector2(0, -14);
            DrawCircle(bolt, 6 + (6 * up), Look.Ink);
            DrawCircle(bolt, 4 + (6 * up), now ? Look.Gold : Look.Violet.Lightened(0.3f));
            return;
        }

        var tip = grip + (Vector2.FromAngle(Mathf.Lerp(0, -Mathf.Pi * 0.6f, Math.Min(1, up * 3))) * 32);
        DrawLine(grip, tip, Look.Ink, 9);
        DrawLine(grip, tip, color, 5);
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

        if (hero.KnockedOut)
        {
            DrawEllipse(at, 20, 9, color.Darkened(0.15f));
            DrawCircle(at + new Vector2(20, -3), 8, color.Lightened(0.15f));
            DrawMore(hero, at + new Vector2(8, 22));
            DrawPicture("fx.actor.stunned", at + new Vector2(20, -12), 32);
            DrawWords(at + new Vector2(0, -28), $"{hero.Def.DisplayName}, out {Math.Ceiling(hero.KnockedOutSeconds)} s", Look.Ivory);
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

        DrawMore(hero, at);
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
        DrawEllipse(at, 14, 6, new Color(Look.Ink, 0.5f));
        var dim = _sight.InSight.Contains(loot.Tile) ? Colors.White : new Color(1, 1, 1, 0.5f);
        var size = DrawIcon(loot.Item.DefId, at + new Vector2(0, 4), 40, dim);
        if (_data.IsCursed(loot.Item))
        {
            DrawPicture("fx.marker.cursed", at + new Vector2(14, -34), 20);
        }

        if (loot.Item.InstanceId == Chosen)
        {
            DrawRect(new Rect2(at - new Vector2((size.X / 2) + 4, size.Y), size + new Vector2(8, 8)), Look.Amber, false, 2);
        }
    }

    /// <summary>The picture of an item that stands on a spot, no higher or wider than given.</summary>
    /// <returns>How big it came out.</returns>
    protected Vector2 DrawIcon(string defId, Vector2 bottom, float most, Color tint)
    {
        var (atlas, region) = _data.Picture($"item.icon.{defId}");
        var size = region.Size * Math.Min(1, most / Math.Max(region.Size.X, region.Size.Y));
        DrawTextureRectRegion(atlas, new Rect2(bottom - new Vector2(size.X / 2, size.Y), size), region, tint);
        return size;
    }

    /// <summary>Little wheels, one for each Cog.</summary>
    private void DrawCogs(CogPile pile, Vector2 at)
    {
        var bright = _sight.InSight.Contains(pile.Tile) ? 1 : 0.5f;
        DrawEllipse(at, 14, 6, new Color(Look.Ink, 0.5f));
        for (var i = 0; i < pile.Cogs; i++)
        {
            var middle = at + new Vector2(((i % 3) * 10) - (i < 3 ? 10 : 5), i < 3 ? -4 : -11);
            for (var tooth = 0; tooth < 8; tooth++)
            {
                DrawLine(middle, middle + (Vector2.FromAngle(tooth * Mathf.Pi / 4) * 7.5f), new Color(Look.Gold.Darkened(0.2f), bright), 2.5f);
            }

            DrawCircle(middle, 5.5f, new Color(Look.Gold, bright));
            DrawCircle(middle, 2, new Color(Look.Ink, bright));
        }
    }

    private void DrawExit(ExitSpot exit, Vector2 at)
    {
        if (exit == _floor!.Population.WayDown)
        {
            Diamond(at, 0.9f, Look.Ink);
            Diamond(at + new Vector2(0, 3), 0.6f, Look.Slate);
            DrawWords(at + new Vector2(0, -20), "Stairs down", Look.Ivory);
            return;
        }

        var goblin = _stage.Play.Goblin;
        DrawRect(new Rect2(at + new Vector2(-18, -44), 36, 44), goblin.DumbwaiterHere ? Look.Amber : Look.Oak);
        DrawRect(new Rect2(at + new Vector2(-18, -44), 36, 44), Look.Bone, false, 2);
        DrawWords(at + new Vector2(0, -52), goblin.DumbwaiterHere ? "Dumbwaiter is here" : "Dumbwaiter", Look.Ivory);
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

    protected void DrawEllipse(Vector2 middle, float halfWidth, float halfHeight, Color color)
    {
        DrawSetTransform(middle, 0, new Vector2(1, halfHeight / halfWidth));
        DrawCircle(Vector2.Zero, halfWidth, color);
        DrawSetTransform(Vector2.Zero);
    }

    private void Diamond(Vector2 middle, float scale, Color color) => DrawColoredPolygon(
        [
            middle + new Vector2(0, -Look.HalfTile.Y * scale), middle + new Vector2(Look.HalfTile.X * scale, 0),
            middle + new Vector2(0, Look.HalfTile.Y * scale), middle + new Vector2(-Look.HalfTile.X * scale, 0),
        ],
        color);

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

    protected void DrawWords(Vector2 middle, string words, Color color)
    {
        var at = middle - new Vector2(100, 0);
        DrawStringOutline(ThemeDB.FallbackFont, at, words, HorizontalAlignment.Center, 200, 12, 4, Look.Ink);
        DrawString(ThemeDB.FallbackFont, at, words, HorizontalAlignment.Center, 200, 12, color);
    }

    /// <summary>Floors and walls. They only change after a step, so they are drawn apart from what moves.</summary>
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
            var sight = _owner._sight;
            var map = _owner._stage.Play.Goblin.Map;
            var open = map.Tiles as ICollection<GridPoint> ?? [.. map.Tiles];
            var stone = _owner._floor!.Dungeon.Theme switch
            {
                FloorId.F1_SUNKEN_CISTERN => Look.Slate,
                FloorId.F2_CLOCKWORK_RELIQUARY => Look.Burlap.Darkened(0.35f),
                FloorId.F3_ASHFALL_OSSUARY => Look.Bone.Darkened(0.6f),
                _ => Look.Violet.Lerp(Look.Slate, 0.75f),
            };
            foreach (var tile in sight.Explored.OrderBy(tile => tile.X + tile.Y))
            {
                var light = sight.InSight.Contains(tile) ? 0 : 0.45f;
                var color = map.GroundAt(WorldPoint.MiddleOf(tile)) switch
                {
                    Ground.VENT => Look.Ink.Lightened(0.12f),
                    Ground.CULVERT => Look.Teal.Darkened(0.35f),
                    Ground.CANAL => Look.Teal,
                    Ground.RAFTERS => Look.Oak,
                    _ => stone,
                };
                color = (tile.X + tile.Y) % 2 == 0 ? color : color.Lightened(0.05f);
                Tile(tile, color.Darkened(light));

                var wall = stone.Lightened(0.25f).Darkened(light);
                var (top, right, bottom, left) = Corners(tile);
                if (!open.Contains(tile with { X = tile.X - 1 }))
                {
                    Wall(left, top, wall);
                }

                if (!open.Contains(tile with { Y = tile.Y - 1 }))
                {
                    Wall(top, right, wall.Darkened(0.2f));
                }

                if (!open.Contains(tile with { X = tile.X + 1 }))
                {
                    DrawLine(right, bottom, wall, 3);
                }

                if (!open.Contains(tile with { Y = tile.Y + 1 }))
                {
                    DrawLine(bottom, left, wall, 3);
                }
            }

            DrawMess(sight);
            DrawHiddenDoor(sight);
            _owner.DrawOnGround(this);
            foreach (var dust in _owner._stage.Play.Tricks.Dust)
            {
                DrawColoredPolygon(Circle(Look.ToScreen(dust.At), _owner._dustM)[..^1], new Color(Look.Bone, 0.55f));
            }

            foreach (var hazard in _owner._stage.Play.Supplies.Hazards)
            {
                DrawHazard(hazard);
            }

            var marks = _owner._stage.Play.Supplies.Marks;
            for (var i = 0; i < marks.Count; i++)
            {
                // The arrow points at the newest one, which is the brightest.
                var (at, color) = (Look.ToScreen(marks[i]), new Color(Look.Ivory, i == marks.Count - 1 ? 0.95f : 0.5f));
                DrawLine(at + new Vector2(-14, -7), at + new Vector2(14, 7), color, 4);
                DrawLine(at + new Vector2(-14, 7), at + new Vector2(14, -7), color, 4);
            }

            foreach (var trap in _owner._stage.Play.Traps)
            {
                DrawCircle(Look.ToScreen(trap), 6, Look.Red);
            }
        }

        /// <summary>Puddles and wires. Clouds hang in the air, so they are drawn over everyone.</summary>
        private void DrawHazard(FloorHazard hazard)
        {
            var radius = _owner._stage.Play.Supplies.RadiusM(hazard.Kind);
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

        private void DrawMess(GoblinSight sight)
        {
            foreach (var mess in _owner._floor!.Contents.Mess.Where(mess => sight.Explored.Contains(mess.Tile)))
            {
                var color = mess.Kind switch
                {
                    FightMessKind.BODY => Look.Bone.Darkened(0.3f),
                    FightMessKind.BROKEN_GEAR => Look.SlateLight,
                    _ => Look.Ink,
                };
                DrawCircle(Look.MiddleOf(mess.Tile), mess.Kind == FightMessKind.SCORCH_MARK ? 9 : 5, new Color(color, 0.7f));
            }
        }

        private void DrawHiddenDoor(GoblinSight sight)
        {
            var goblin = _owner._stage.Play.Goblin;
            if (!goblin.PassageSpotted || goblin.PassageOpen)
            {
                return;
            }

            foreach (var tile in goblin.Map.PassageMouths.SelectMany(mouth => mouth).Where(tile => IsNextTo(sight, tile)))
            {
                Tile(tile, Look.Amber.Darkened(0.5f));
                var (top, right, bottom, left) = Corners(tile);
                DrawPolyline([left, top.Lerp(bottom, 0.4f), top.Lerp(bottom, 0.6f), right], Look.Ink, 3);
            }
        }

        private static bool IsNextTo(GoblinSight sight, GridPoint tile) =>
            sight.Explored.Contains(tile with { X = tile.X - 1 }) || sight.Explored.Contains(tile with { X = tile.X + 1 }) ||
            sight.Explored.Contains(tile with { Y = tile.Y - 1 }) || sight.Explored.Contains(tile with { Y = tile.Y + 1 });

        private void Tile(GridPoint tile, Color color)
        {
            var (top, right, bottom, left) = Corners(tile);
            DrawColoredPolygon([top, right, bottom, left], color);
        }

        private void Wall(Vector2 from, Vector2 to, Color color)
        {
            var up = Up * WallHeight;
            DrawColoredPolygon([from, to, to + up, from + up], color);
            DrawLine(from + up, to + up, color.Lightened(0.2f), 2);
        }

        private static (Vector2 Top, Vector2 Right, Vector2 Bottom, Vector2 Left) Corners(GridPoint tile)
        {
            var middle = Look.MiddleOf(tile);
            return (
                middle + new Vector2(0, -Look.HalfTile.Y),
                middle + new Vector2(Look.HalfTile.X, 0),
                middle + new Vector2(0, Look.HalfTile.Y),
                middle + new Vector2(-Look.HalfTile.X, 0));
        }
    }
}
