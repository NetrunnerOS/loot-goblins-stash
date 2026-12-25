using LGS.Core.Data;
using LGS.Core.Determinism;
using LGS.Core.Model;

namespace LGS.ProcGen;

/// <summary>
/// PROPOSED stages 1 to 3 of dungeon generation: the seed and loot budget, the heroes' main
/// route, then the goblins' tunnels and dens. The route is a random walk over a coarse grid of
/// plots that never revisits one, with one room of random size, shape and position in each. Side
/// rooms and dens fill empty plots beside it, and extra corridors close loops.
/// </summary>
public sealed class DungeonGenerator
{
    private static readonly GridPoint[] Directions = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1)];

    private const int MaxAttempts = 500;

    private readonly CatalogBundle _catalog;
    private readonly int _plot;
    private readonly int _minRoom;
    private readonly int _maxRoom;
    private readonly double _campMin;
    private readonly double _campMax;
    private readonly double _vaultMin;
    private readonly double _vaultMax;
    private readonly int _branchLoot;
    private readonly int _minBranches;
    private readonly int _maxBranches;
    private readonly int _maxLoops;
    private readonly int _minDens;
    private readonly int _maxDens;
    private readonly int _minDen;
    private readonly int _maxDen;
    private readonly double _denLoot;
    private readonly int _warrenDens;
    private readonly double _warrenLoot;
    private readonly double _haulShare;
    private readonly double _culvertShare;
    private readonly int _minShortcuts;
    private readonly int _maxShortcuts;
    private readonly double _tunnelsKept;
    private readonly double _hiddenChance;
    private readonly double _secretRoomChance;

    public DungeonGenerator(CatalogBundle catalog, Tuning tuning)
    {
        _catalog = catalog;
        _plot = (int)tuning.Value("procgen.room.cellTiles");
        _minRoom = (int)tuning.Value("procgen.room.minTiles");
        _maxRoom = (int)tuning.Value("procgen.room.maxTiles");
        _campMin = tuning.Value("procgen.camp.positionMin");
        _campMax = tuning.Value("procgen.camp.positionMax");
        _vaultMin = tuning.Value("procgen.vault.lootShareMin");
        _vaultMax = tuning.Value("procgen.vault.lootShareMax");

        _branchLoot = (int)tuning.Value("procgen.branch.lootWeight");
        _minBranches = (int)tuning.Value("procgen.branch.countMin");
        _maxBranches = (int)tuning.Value("procgen.branch.countMax");
        _maxLoops = (int)tuning.Value("procgen.loop.countMax");
        _minDens = (int)tuning.Value("procgen.den.countMin");
        _maxDens = (int)tuning.Value("procgen.den.countMax");
        _minDen = (int)tuning.Value("procgen.den.minTiles");
        _maxDen = (int)tuning.Value("procgen.den.maxTiles");
        _denLoot = tuning.Value("procgen.den.lootShare");
        _warrenDens = (int)tuning.Value("mood.ratWarren.dens");
        _warrenLoot = tuning.Value("mood.ratWarren.lootShare");
        _haulShare = tuning.Value("mood.haulDay.campShare");
        _culvertShare = tuning.Value("procgen.tunnel.culvertShare");
        _minShortcuts = (int)tuning.Value("procgen.tunnel.shortcutsMin");
        _maxShortcuts = (int)tuning.Value("procgen.tunnel.shortcutsMax");
        _tunnelsKept = tuning.Value("procgen.tunnel.keepShare");
        _hiddenChance = tuning.Value("procgen.hidden.chance");
        _secretRoomChance = tuning.Value("procgen.secretRoom.chance");

        // In its plot, a room keeps clear of the two-tile tunnel lane and of one tile of rock on
        // each side. Rooms need more than half of what is left, so that two rooms side by side
        // always overlap by the two tiles a straight corridor needs.
        var space = _plot - 4;
        if (_minRoom < 5 || _maxRoom < _minRoom || _maxRoom > space || (2 * _minRoom) - space < 2 ||
            _branchLoot < 1 || _minBranches < 1 || _maxBranches < _minBranches || _maxLoops < 1 ||
            _minDens < 1 || _maxDens < _minDens || _maxDens > 4 || _warrenDens is < 1 or > 4 ||
            _warrenLoot is < 0 or >= 1 || _haulShare is < 0 or > 1 || _minDen < 3 || _maxDen < _minDen ||
            _maxDen > _plot - 4 || _vaultMax + _denLoot >= 1 ||
            _minShortcuts < 0 || _maxShortcuts < _minShortcuts || _culvertShare is < 0 or > 0.5 ||
            _tunnelsKept is < 0 or > 1 || _hiddenChance is < 0 or > 1 ||
            _secretRoomChance is < 0 or > 1)
        {
            throw new DataValidationException(
                "Tuning data is invalid.", ["procgen: room counts or sizes do not fit together."]);
        }
    }

    /// <summary>Use <see cref="RandomStream.FreshSeed"/> for a new run, or an old seed to replay one.</summary>
    /// <param name="floorNumber">1 to 12, and one of the theme's own floors.</param>
    public Dungeon Generate(FloorDef theme, int floorNumber, long seed, MoodId mood = MoodId.CALM)
    {
        if (!theme.Covers(floorNumber))
        {
            throw new ArgumentOutOfRangeException(
                nameof(floorNumber), floorNumber, $"{theme.Id} does not cover this floor.");
        }

        var streams = new Streams(
            Stream("layout"), Stream("dens"), Stream("loot"), Stream("tunnels"), Stream("hidden"), Stream("secret"));
        var hiddenKind = RollHiddenPassage(theme, streams.Hidden);
        RoomArchetypeId? lair = RunPlan.For(_catalog, theme, seed).Lairs.TryGetValue(floorNumber, out var found)
            ? found
            : null;

        // Where the vault counts as a lair itself, the other lair guards the room outside it.
        // Everywhere else a lair is one more side room.
        var guardsVault = lair is not null && theme.SpecialistLairs.Contains(RoomArchetypeId.HIGH_SECURITY_VAULT);
        var plan = new Plan(
            theme,
            mood,
            lair,
            guardsVault,
            streams.Layout.Next(theme.MinRooms, theme.MaxRooms),
            streams.Layout.Next(_minBranches, _maxBranches) + (lair is null || guardsVault ? 0 : 1),
            streams.Layout.Next(1, _maxLoops),
            streams.Dens.Next(_minDens, _maxDens) is var dens && mood == MoodId.RAT_WARREN ? _warrenDens : dens,
            hiddenKind,
            HasVault: theme.HasVault(floorNumber),
            HasSecretRoom: streams.Secret.NextDouble() < _secretRoomChance && hiddenKind is not null);

        // A walk that never turns has no room for a loop, now and then a loop walls off a den, and
        // sometimes no room is far enough from the entrance for the way home.
        // The counts above stay as rolled, so trying again does not favour smaller floors.
        for (var attempt = 0; attempt < MaxAttempts; attempt++)
        {
            if (TryGenerate(plan, floorNumber, seed, streams) is { } dungeon)
            {
                return dungeon;
            }
        }

        throw new InvalidOperationException($"No layout found for floor {floorNumber}, seed {seed}.");

        RandomStream Stream(string name) => new(seed, $"floor{floorNumber}.{name}");
    }

    private sealed record Streams(
        RandomStream Layout,
        RandomStream Dens,
        RandomStream Loot,
        RandomStream Tunnels,
        RandomStream Hidden,
        RandomStream Secret);

    private sealed record Plan(
        FloorDef Theme,
        MoodId Mood,
        RoomArchetypeId? Lair,
        bool LairGuardsVault,
        int RoomCount,
        int BranchCount,
        int LoopCount,
        int DenCount,
        HiddenPassageKind? HiddenKind,
        bool HasVault,
        bool HasSecretRoom);

    private Dungeon? TryGenerate(Plan plan, int floorNumber, long seed, Streams streams)
    {
        var layout = streams.Layout;
        var theme = plan.Theme;
        var count = plan.RoomCount;
        var route = Walk(count, layout);
        if (Branch(route, plan.BranchCount, layout) is not { } branches)
        {
            return null;
        }

        GridPoint[] plots = [.. route, .. branches.Select(branch => branch.Plot)];
        (int From, int To)[] joined =
        [
            .. Enumerable.Range(0, count - 1).Select(index => (index, index + 1)),
            .. branches.Select((branch, index) => (branch.Parent, count + index)),
        ];
        var loops = Loops(plots, joined, vault: plan.HasVault ? count - 1 : null, plan.LoopCount, layout);
        if (loops.Length == 0)
        {
            return null;
        }

        joined = [.. joined, .. loops];
        var firstDen = plots.Length;
        var free = FreePlots(plots, streams.Dens);
        plots = [.. plots, .. free.Take(plan.DenCount)];
        if (plan.HasSecretRoom)
        {
            plots = [.. plots, FreePlots(plots, streams.Secret)[0]];
        }

        // Moves every plot so that the map starts at (0, 0).
        var (left, top) = (plots.Min(plot => plot.X), plots.Min(plot => plot.Y));
        plots = [.. plots.Select(plot => new GridPoint(plot.X - left, plot.Y - top))];

        var archetypes = Archetypes(plan, layout);
        var denShare = plan.Mood == MoodId.RAT_WARREN ? _warrenLoot : _denLoot;
        var denLoot = Split((int)Math.Round(theme.LootBudgetGP * denShare), plan.DenCount, streams.Loot);
        var roomLoot = RoomLoot(plan, theme.LootBudgetGP - denLoot.Sum(), streams.Loot);
        if (plan.Mood == MoodId.HAUL_DAY)
        {
            HaulToCamp(roomLoot, archetypes);
        }

        var rooms = Enumerable.Range(0, firstDen)
            .Select(index => Place(
                index, plots[index], _minRoom, _maxRoom, Shape(theme, layout), roomLoot[index], layout) with
            {
                Archetype = archetypes[index],
            })
            .ToArray();
        var dens = Enumerable.Range(firstDen, plan.DenCount)
            .Select(index => Place(
                index, plots[index], _minDen, _maxDen, RoomShape.RECTANGLE, denLoot[index - firstDen], streams.Dens))
            .ToArray();
        var secretRoom = plan.HasSecretRoom
            ? new SecretRoom(
                (SecretBoon)streams.Secret.Next(0, Enum.GetValues<SecretBoon>().Length - 1),
                Place(
                    plots.Length - 1, plots[^1], _minRoom, _minRoom, Shape(theme, streams.Secret), 0, streams.Secret))
            : null;
        var corridors = joined.Select(pair => Connect(rooms[pair.From], rooms[pair.To], layout)).ToArray();

        // The last lane needs its two tiles and one of rock beyond them.
        var size = new GridFootprint(
            ((plots.Max(plot => plot.X) + 1) * _plot) + 4,
            ((plots.Max(plot => plot.Y) + 1) * _plot) + 4);
        DungeonRoom[] roomsAndDens = [.. rooms, .. dens];
        var tunnels = Tunnels(
            new TunnelDigger(size, _plot, roomsAndDens, corridors, streams.Tunnels),
            plots, count, firstDen, plan.DenCount, joined, streams.Tunnels);
        if (tunnels is null)
        {
            return null;
        }

        var hidden = plan.HiddenKind is { } kind
            ? DigHiddenPassage(
                kind, size, roomsAndDens, secretRoom, [.. corridors, .. tunnels], count, joined, streams.Hidden)
            : null;
        var dungeon = new Dungeon(
            seed, floorNumber, theme.Id, size, rooms[..count], rooms[count..], dens, corridors, tunnels, hidden)
        {
            Mood = plan.Mood,
        };
        return Populator.WaysHome(dungeon).Count > 0 ? dungeon : null;
    }

    /// <summary>One roll per floor. When it succeeds, the kind is random too.</summary>
    private HiddenPassageKind? RollHiddenPassage(FloorDef theme, RandomStream random)
    {
        if (random.NextDouble() >= _hiddenChance)
        {
            return null;
        }

        List<HiddenPassageKind> kinds = [HiddenPassageKind.CRACKED_WALL, HiddenPassageKind.BOLTED_SHORTCUT];
        if (theme.SpecialistLairs.Contains(RoomArchetypeId.MURK_CANAL))
        {
            kinds.Add(HiddenPassageKind.CANAL);
        }

        if (theme.SpecialistLairs.Contains(RoomArchetypeId.CARRION_RAFTERS))
        {
            kinds.Add(HiddenPassageKind.RAFTERS);
        }

        return kinds[random.Next(0, kinds.Count - 1)];
    }

    /// <summary>
    /// Joins two main rooms, or a main room to the secret room when there is one. Tunnels can cut
    /// some rooms off from each other, so this takes the first random pair that fits.
    /// </summary>
    private HiddenPassage? DigHiddenPassage(
        HiddenPassageKind kind,
        GridFootprint size,
        DungeonRoom[] roomsAndDens,
        SecretRoom? secretRoom,
        Passage[] obstacles,
        int roomCount,
        (int From, int To)[] joined,
        RandomStream random)
    {
        var mainRooms = Enumerable.Range(0, roomCount);
        (int From, int To)[] pairs = secretRoom is null
            ? [.. from a in mainRooms from b in mainRooms where b > a + 1 && !joined.Contains((a, b)) select (a, b)]
            : [.. mainRooms.Select(room => (room, secretRoom.Room.Index))];
        random.Shuffle(pairs);

        DungeonRoom[] all = secretRoom is null ? roomsAndDens : [.. roomsAndDens, secretRoom.Room];
        var digger = new TunnelDigger(size, _plot, all, obstacles, random);
        var route = pairs.Select(pair => digger.TryDig(PassageKind.HIDDEN, pair.From, pair.To))
            .FirstOrDefault(passage => passage is not null);
        return route is null ? null : new HiddenPassage(kind, route, secretRoom);
    }

    /// <summary>Empty plots beside the given ones, in random order.</summary>
    private static GridPoint[] FreePlots(GridPoint[] taken, RandomStream random)
    {
        var free = taken.SelectMany(Neighbours).Distinct().Except(taken).ToArray();
        random.Shuffle(free);
        return free;
    }

    /// <summary>Side rooms, each off a random main room that is not the last one.</summary>
    private static (GridPoint Plot, int Parent)[]? Branch(GridPoint[] route, int count, RandomStream random)
    {
        var free = FreePlots(route[..^1], random).Except(route).Take(count).ToArray();
        return free.Length < count ? null : [.. free.Select(plot => (plot, Parent(plot)))];

        int Parent(GridPoint plot)
        {
            var beside = Enumerable.Range(0, route.Length - 1)
                .Where(room => Neighbours(route[room]).Contains(plot))
                .ToArray();
            return beside[random.Next(0, beside.Length - 1)];
        }
    }

    /// <summary>
    /// Up to <paramref name="count"/> extra pairs of side-by-side rooms to join. The rooms are
    /// already connected another way, so each pair closes a loop. A vault keeps its one door.
    /// </summary>
    private static (int From, int To)[] Loops(
        GridPoint[] plots, (int From, int To)[] joined, int? vault, int count, RandomStream random)
    {
        var pairs = (
            from a in Enumerable.Range(0, plots.Length)
            from b in Enumerable.Range(0, plots.Length)
            where a < b && a != vault && b != vault && Distance(plots[a], plots[b]) == 1 && !joined.Contains((a, b))
            select (a, b)).ToArray();
        random.Shuffle(pairs);
        return pairs[..Math.Min(count, pairs.Length)];
    }

    private static int Distance(GridPoint a, GridPoint b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);

    private static RoomShape Shape(FloorDef theme, RandomStream random)
    {
        var shapes = Enum.GetValues<RoomShape>()
            .SelectMany(shape => Enumerable.Repeat(shape, theme.RoomShapes.GetValueOrDefault(shape)))
            .ToArray();
        return shapes[random.Next(0, shapes.Length - 1)];
    }

    // Plot (0, 0) starts at tile (1, 1): its lane fills offsets 0 and 1, rock offset 2, and the
    // next lane starts at offset 14.
    private DungeonRoom Place(
        int index, GridPoint plot, int min, int max, RoomShape shape, int loot, RandomStream random)
    {
        var size = new GridFootprint(random.Next(min, max), random.Next(min, max));
        var origin = new GridPoint(
            (plot.X * _plot) + 1 + random.Next(3, _plot - size.Width - 1),
            (plot.Y * _plot) + 1 + random.Next(3, _plot - size.Height - 1));
        return new DungeonRoom(index, origin, size, loot)
        {
            Shape = shape,
            Floor = RoomShapes.Carve(shape, origin, size, random),
        };
    }

    /// <summary>
    /// One tunnel per den, to a room beside it, and up to a few shortcuts that skip at least one
    /// main room but never run from the entrance to the last room. Null when a den cannot be reached.
    /// </summary>
    private Passage[]? Tunnels(
        TunnelDigger digger,
        GridPoint[] plots,
        int roomCount,
        int firstDen,
        int denCount,
        (int From, int To)[] joined,
        RandomStream random)
    {
        var dens = new List<(int From, int To)>();
        for (var den = firstDen; den < firstDen + denCount; den++)
        {
            var beside = Enumerable.Range(0, firstDen).Where(room => Distance(plots[room], plots[den]) == 1).ToArray();
            random.Shuffle(beside);
            var open = beside.Where(room => Fits((room, den))).Take(1).ToArray();
            if (open.Length == 0)
            {
                return null;
            }

            dens.Add((open[0], den));
        }

        var pairs = (
            from a in Enumerable.Range(0, roomCount)
            from b in Enumerable.Range(0, roomCount)
            where b > a + 1 && b - a < roomCount - 1 && Distance(plots[a], plots[b]) <= 3 && !joined.Contains((a, b))
            select (From: a, To: b)).ToArray();
        random.Shuffle(pairs);
        var shortcuts = pairs.Where(Fits).Take(random.Next(_minShortcuts, _maxShortcuts)).ToArray();
        var kept = Math.Max(denCount, (int)Math.Floor(((denCount + shortcuts.Length) * _tunnelsKept) + 1e-9));

        // The order is random, except that a den comes last. Culverts are taken from the front, so
        // the Hobgoblin can never reach every den.
        (int From, int To)[] links = [.. dens.Skip(1), .. shortcuts.Take(kept - denCount)];
        random.Shuffle(links);
        links = [.. links, dens[0]];
        var culverts = (int)Math.Round(links.Length * _culvertShare);
        return [.. links.Select((link, index) =>
            digger.TryDig(index < culverts ? PassageKind.CULVERT : PassageKind.VENT, link.From, link.To)!)];

        bool Fits((int From, int To) link) => digger.TryDig(PassageKind.VENT, link.From, link.To) is not null;
    }

    private static IEnumerable<GridPoint> Neighbours(GridPoint plot) =>
        Directions.Select(step => new GridPoint(plot.X + step.X, plot.Y + step.Y));

    /// <summary>Visits <paramref name="count"/> different plots, backing out of dead ends.</summary>
    private static GridPoint[] Walk(int count, RandomStream random)
    {
        var path = new List<GridPoint> { new(0, 0) };
        var visited = new HashSet<GridPoint>(path);
        Extend();
        return [.. path];

        bool Extend()
        {
            if (path.Count == count)
            {
                return true;
            }

            var order = Neighbours(path[^1]).ToArray();
            random.Shuffle(order);
            foreach (var next in order)
            {
                if (!visited.Add(next))
                {
                    continue;
                }

                path.Add(next);
                if (Extend())
                {
                    return true;
                }

                path.RemoveAt(path.Count - 1);
                visited.Remove(next);
            }

            return false;
        }
    }

    private RoomArchetypeId[] Archetypes(Plan plan, RandomStream random)
    {
        var last = plan.RoomCount - 1;
        var guard = plan.LairGuardsVault ? last - 1 : last;

        // A vault floor keeps a room between the camp and the vault, for the way home.
        var campLimit = plan.HasVault ? guard - 2 : last - 1;
        var campFrom = Math.Clamp((int)Math.Ceiling(last * _campMin), 2, campLimit);
        var campTo = Math.Clamp((int)Math.Floor(last * _campMax), campFrom, campLimit);
        var camp = random.Next(campFrom, campTo);

        // Room 1 is always a fight, so heroes have a reason to need the camp.
        var route = Enumerable.Range(0, plan.RoomCount).Select(index =>
            index == last ? (plan.HasVault ? RoomArchetypeId.HIGH_SECURITY_VAULT : RoomArchetypeId.HERO_SPINE_HUB)
            : index == guard ? plan.Lair!.Value
            : index == camp ? RoomArchetypeId.CAMP_ALCOVE
            : index == 0 ? RoomArchetypeId.HERO_SPINE_HUB
            : index == 1 || random.Next(0, 1) == 0 ? RoomArchetypeId.SKIRMISH
            : RoomArchetypeId.HERO_SPINE_HUB).ToArray();
        if (plan.HasVault)
        {
            route[random.Next(camp + 1, guard - 1)] = RoomArchetypeId.HERO_SPINE_HUB;
        }

        var branches = Enumerable.Range(0, plan.BranchCount).Select(index =>
            index == plan.BranchCount - 1 && plan.Lair is { } lair && !plan.LairGuardsVault ? lair
            : random.Next(0, 1) == 0 ? RoomArchetypeId.SKIRMISH : RoomArchetypeId.STOREROOM);
        return [.. route, .. branches];
    }

    /// <summary>
    /// Shares what the dens leave, with none at the entrance. A vault's gold comes on top of that. Without
    /// one, the side rooms get larger parts, so that leaving the main route still pays.
    /// </summary>
    private int[] RoomLoot(Plan plan, int amount, RandomStream random)
    {
        var (count, branches) = (plan.RoomCount, plan.BranchCount);
        if (!plan.HasVault)
        {
            return [0, .. Split(
                amount, count - 1 + branches, random, part => part < count - 1 ? 1 : _branchLoot)];
        }

        var vaultShare = _vaultMin + (random.NextDouble() * (_vaultMax - _vaultMin));
        var vault = (int)Math.Round(plan.Theme.LootBudgetGP * vaultShare);
        var others = Split(amount, count - 2 + branches, random);
        return [0, .. others[..(count - 2)], vault, .. others[(count - 2)..]];
    }

    /// <summary>The heroes have already carried a share of every room but the vault to their camp.</summary>
    private void HaulToCamp(int[] roomLoot, RoomArchetypeId[] archetypes)
    {
        var camp = Array.IndexOf(archetypes, RoomArchetypeId.CAMP_ALCOVE);
        for (var room = 0; room < roomLoot.Length; room++)
        {
            if (archetypes[room] is not (RoomArchetypeId.CAMP_ALCOVE or RoomArchetypeId.HIGH_SECURITY_VAULT))
            {
                var hauled = (int)(roomLoot[room] * _haulShare);
                roomLoot[room] -= hauled;
                roomLoot[camp] += hauled;
            }
        }
    }

    /// <summary>Splits an amount into uneven parts that add up to it exactly.</summary>
    private static int[] Split(int amount, int parts, RandomStream random, Func<int, int>? size = null)
    {
        var weights = Enumerable.Range(0, parts)
            .Select(part => random.Next(50, 150) * (size?.Invoke(part) ?? 1))
            .ToArray();
        var weightLeft = weights.Sum();
        var split = new int[parts];
        for (var i = 0; i < parts; i++)
        {
            split[i] = (int)((long)amount * weights[i] / weightLeft);
            amount -= split[i];
            weightLeft -= weights[i];
        }

        return split;
    }

    /// <summary>
    /// A straight corridor between two rooms in neighbouring plots, at a random spot where both
    /// rooms are wide enough for it. It runs from the middle of one to the middle of the other, so
    /// it reaches floor in rooms of any shape.
    /// </summary>
    private Passage Connect(DungeonRoom from, DungeonRoom to, RandomStream random)
    {
        var sideways = (from.Origin.X - 1) / _plot != (to.Origin.X - 1) / _plot;
        GridPoint start, end;
        if (sideways)
        {
            var y = Overlap(from.Origin.Y, from.Size.Height, to.Origin.Y, to.Size.Height);
            (start, end) = (new GridPoint(from.Center.X, y), new GridPoint(to.Center.X, y));
        }
        else
        {
            var x = Overlap(from.Origin.X, from.Size.Width, to.Origin.X, to.Size.Width);
            (start, end) = (new GridPoint(x, from.Center.Y), new GridPoint(x, to.Center.Y));
        }

        return new Passage(PassageKind.CORRIDOR, from.Index, to.Index, [.. Line(start, end)]);

        int Overlap(int start1, int length1, int start2, int length2) =>
            random.Next(Math.Max(start1, start2), Math.Min(start1 + length1, start2 + length2) - 2);
    }

    private static IEnumerable<GridPoint> Line(GridPoint from, GridPoint to)
    {
        var step = new GridPoint(Math.Sign(to.X - from.X), Math.Sign(to.Y - from.Y));
        for (var tile = from; tile != to; tile = new GridPoint(tile.X + step.X, tile.Y + step.Y))
        {
            yield return tile;
        }

        yield return to;
    }
}
