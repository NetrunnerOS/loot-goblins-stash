using LGS.Core.Data;
using LGS.Core.Determinism;
using LGS.Core.Model;

namespace LGS.ProcGen;

/// <summary>
/// PROPOSED stages 1 to 3 of dungeon generation: the seed and loot budget, the heroes' main
/// route, then the goblins' tunnels and dens. The route is a random walk over a coarse grid of
/// plots that never revisits one, with one room of random size and position in each. Dens fill
/// empty plots beside the route.
/// </summary>
public sealed class DungeonGenerator
{
    private static readonly GridPoint[] Directions = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1)];

    private readonly int _firstFloorMinRooms;
    private readonly int _roomsPerFloor;
    private readonly int _extraRooms;
    private readonly int _plot;
    private readonly int _minRoom;
    private readonly int _maxRoom;
    private readonly double _campMin;
    private readonly double _campMax;
    private readonly double _vaultMin;
    private readonly double _vaultMax;
    private readonly int _minDens;
    private readonly int _maxDens;
    private readonly int _minDen;
    private readonly int _maxDen;
    private readonly double _denLoot;
    private readonly double _culvertShare;
    private readonly int _minShortcuts;
    private readonly int _maxShortcuts;
    private readonly double _tunnelsKept;
    private readonly double _hiddenChance;
    private readonly double _secretRoomChance;

    public DungeonGenerator(Tuning tuning)
    {
        _firstFloorMinRooms = (int)tuning.Value("procgen.spine.firstFloorMinRooms");
        _roomsPerFloor = (int)tuning.Value("procgen.spine.roomsPerFloor");
        _extraRooms = (int)tuning.Value("procgen.spine.extraRoomsMax");
        _plot = (int)tuning.Value("procgen.room.cellTiles");
        _minRoom = (int)tuning.Value("procgen.room.minTiles");
        _maxRoom = (int)tuning.Value("procgen.room.maxTiles");
        _campMin = tuning.Value("procgen.camp.positionMin");
        _campMax = tuning.Value("procgen.camp.positionMax");
        _vaultMin = tuning.Value("procgen.vault.lootShareMin");
        _vaultMax = tuning.Value("procgen.vault.lootShareMax");

        _minDens = (int)tuning.Value("procgen.den.countMin");
        _maxDens = (int)tuning.Value("procgen.den.countMax");
        _minDen = (int)tuning.Value("procgen.den.minTiles");
        _maxDen = (int)tuning.Value("procgen.den.maxTiles");
        _denLoot = tuning.Value("procgen.den.lootShare");
        _culvertShare = tuning.Value("procgen.tunnel.culvertShare");
        _minShortcuts = (int)tuning.Value("procgen.tunnel.shortcutsMin");
        _maxShortcuts = (int)tuning.Value("procgen.tunnel.shortcutsMax");
        _tunnelsKept = tuning.Value("procgen.tunnel.keepShare");
        _hiddenChance = tuning.Value("procgen.hidden.chance");
        _secretRoomChance = tuning.Value("procgen.secretRoom.chance");

        // A route needs an entrance, a fight, a camp and a vault. In its plot, a room keeps clear
        // of the two-tile tunnel lane and of one tile of rock on each side. A route of four rooms
        // or more always has four empty plots beside it for dens.
        if (_firstFloorMinRooms < 4 || _minRoom < 5 || _maxRoom < _minRoom || _maxRoom > _plot - 4 ||
            _minDens < 1 || _maxDens < _minDens || _maxDens > 4 || _minDen < 3 || _maxDen < _minDen ||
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
    public Dungeon Generate(FloorDef floor, long seed)
    {
        var layout = new RandomStream(seed, $"{floor.Id}.layout");
        var minRooms = _firstFloorMinRooms + (_roomsPerFloor * (floor.Index - 1));
        var count = layout.Next(minRooms, minRooms + _extraRooms);

        var route = Walk(count, layout);
        var archetypes = Archetypes(count, layout);
        var dens = new RandomStream(seed, $"{floor.Id}.dens");
        var denPlots = DenPlots(route, dens);

        var hiddenStream = new RandomStream(seed, $"{floor.Id}.hidden");
        var hiddenKind = RollHiddenPassage(floor, hiddenStream);
        var secretStream = new RandomStream(seed, $"{floor.Id}.secret");
        var hasSecretRoom = secretStream.NextDouble() < _secretRoomChance && hiddenKind is not null;

        // Moves every plot so that the map starts at (0, 0). A secret room's plot comes last.
        GridPoint[] plots = [.. route, .. denPlots];
        if (hasSecretRoom)
        {
            plots = [.. plots, SecretPlot(plots, secretStream)];
        }

        var (left, top) = (plots.Min(plot => plot.X), plots.Min(plot => plot.Y));
        plots = [.. plots.Select(plot => new GridPoint(plot.X - left, plot.Y - top))];

        var lootStream = new RandomStream(seed, $"{floor.Id}.loot");
        var denLoot = Split((int)Math.Round(floor.LootBudgetGP * _denLoot), denPlots.Length, lootStream);
        var roomLoot = RoomLoot(count, floor.LootBudgetGP, denLoot.Sum(), lootStream);
        var rooms = Enumerable.Range(0, count)
            .Select(index => Place(index, plots[index], _minRoom, _maxRoom, roomLoot[index], layout) with
            {
                Archetype = archetypes[index],
            })
            .ToArray();
        var denRooms = Enumerable.Range(count, denPlots.Length)
            .Select(index => Place(index, plots[index], _minDen, _maxDen, denLoot[index - count], dens))
            .ToArray();
        var secretRoom = hasSecretRoom
            ? new SecretRoom(
                (SecretBoon)secretStream.Next(0, Enum.GetValues<SecretBoon>().Length - 1),
                Place(plots.Length - 1, plots[^1], _minRoom, _minRoom, 0, secretStream))
            : null;
        var corridors = rooms.Zip(rooms.Skip(1), Connect).ToArray();

        // The last lane needs its two tiles and one of rock beyond them.
        var size = new GridFootprint(
            ((plots.Max(plot => plot.X) + 1) * _plot) + 4,
            ((plots.Max(plot => plot.Y) + 1) * _plot) + 4);
        var tunnelStream = new RandomStream(seed, $"{floor.Id}.tunnels");
        var digger = new TunnelDigger(size, _plot, [.. rooms, .. denRooms], corridors, tunnelStream);
        var links = Links(plots[..(count + denPlots.Length)], count, tunnelStream);
        var culverts = (int)Math.Round(links.Length * _culvertShare);
        var tunnels = links
            .Select((link, index) => digger.Dig(
                index < culverts ? PassageKind.CULVERT : PassageKind.VENT, link.From, link.To))
            .ToArray();
        var hidden = hiddenKind is { } kind
            ? DigHiddenPassage(kind, size, [.. rooms, .. denRooms], secretRoom, [.. corridors, .. tunnels], count, hiddenStream)
            : null;
        return new Dungeon(seed, floor.Id, size, rooms, denRooms, corridors, tunnels, hidden);
    }

    /// <summary>One roll per floor. When it succeeds, the kind is random too.</summary>
    private HiddenPassageKind? RollHiddenPassage(FloorDef floor, RandomStream random)
    {
        if (random.NextDouble() >= _hiddenChance)
        {
            return null;
        }

        List<HiddenPassageKind> kinds = [HiddenPassageKind.CRACKED_WALL, HiddenPassageKind.BOLTED_SHORTCUT];
        if (floor.SpecialistLairs.Contains(RoomArchetypeId.MURK_CANAL))
        {
            kinds.Add(HiddenPassageKind.CANAL);
        }

        if (floor.SpecialistLairs.Contains(RoomArchetypeId.CARRION_RAFTERS))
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
        RandomStream random)
    {
        var mainRooms = Enumerable.Range(0, roomCount);
        (int From, int To)[] pairs = secretRoom is null
            ? [.. from a in mainRooms from b in mainRooms where b > a + 1 select (a, b)]
            : [.. mainRooms.Select(room => (room, secretRoom.Room.Index))];
        random.Shuffle(pairs);

        DungeonRoom[] all = secretRoom is null ? roomsAndDens : [.. roomsAndDens, secretRoom.Room];
        var digger = new TunnelDigger(size, _plot, all, obstacles, random);
        var route = pairs.Select(pair => digger.TryDig(PassageKind.HIDDEN, pair.From, pair.To))
            .FirstOrDefault(passage => passage is not null);
        return route is null ? null : new HiddenPassage(kind, route, secretRoom);
    }

    private static GridPoint SecretPlot(GridPoint[] taken, RandomStream random)
    {
        var free = taken.SelectMany(Neighbours).Distinct().Except(taken).ToArray();
        return free[random.Next(0, free.Length - 1)];
    }

    // Plot (0, 0) starts at tile (1, 1): its lane fills offsets 0 and 1, rock offset 2, and the
    // next lane starts at offset 14.
    private DungeonRoom Place(int index, GridPoint plot, int min, int max, int loot, RandomStream random)
    {
        var size = new GridFootprint(random.Next(min, max), random.Next(min, max));
        var origin = new GridPoint(
            (plot.X * _plot) + 1 + random.Next(3, _plot - size.Width - 1),
            (plot.Y * _plot) + 1 + random.Next(3, _plot - size.Height - 1));
        return new DungeonRoom(index, origin, size, loot);
    }

    private GridPoint[] DenPlots(GridPoint[] route, RandomStream random)
    {
        var free = route.SelectMany(Neighbours).Distinct().Except(route).ToArray();
        random.Shuffle(free);
        return free[..random.Next(_minDens, _maxDens)];
    }

    /// <summary>
    /// Pairs of rooms to join: one tunnel per den, to a main room beside it, and up to a few
    /// shortcuts that skip at least one main room. The order is random, except that a den comes last:
    /// culverts are taken from the front, so the Hobgoblin can never reach every den.
    /// </summary>
    private (int From, int To)[] Links(GridPoint[] plots, int roomCount, RandomStream random)
    {
        var dens = Enumerable.Range(roomCount, plots.Length - roomCount).Select(den =>
        {
            var beside = Enumerable.Range(0, roomCount).Where(room => Distance(room, den) == 1).ToArray();
            return (From: beside[random.Next(0, beside.Length - 1)], To: den);
        }).ToArray();

        var shortcuts = (
            from a in Enumerable.Range(0, roomCount)
            from b in Enumerable.Range(0, roomCount)
            where b > a + 1 && Distance(a, b) <= 3
            select (From: a, To: b)).ToArray();
        random.Shuffle(shortcuts);

        var rolled = dens.Length + Math.Min(shortcuts.Length, random.Next(_minShortcuts, _maxShortcuts));
        var kept = Math.Max(dens.Length, (int)Math.Floor((rolled * _tunnelsKept) + 1e-9));
        (int, int)[] links = [.. dens[1..], .. shortcuts.Take(kept - dens.Length)];
        random.Shuffle(links);
        return [.. links, dens[0]];

        int Distance(int a, int b) => Math.Abs(plots[a].X - plots[b].X) + Math.Abs(plots[a].Y - plots[b].Y);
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

    private RoomArchetypeId[] Archetypes(int count, RandomStream random)
    {
        var last = count - 1;
        var campFrom = Math.Clamp((int)Math.Ceiling(last * _campMin), 2, last - 1);
        var campTo = Math.Clamp((int)Math.Floor(last * _campMax), campFrom, last - 1);
        var camp = random.Next(campFrom, campTo);

        // Room 1 is always a fight, so heroes have a reason to need the camp.
        return [.. Enumerable.Range(0, count).Select(index =>
            index == last ? RoomArchetypeId.HIGH_SECURITY_VAULT
            : index == camp ? RoomArchetypeId.CAMP_ALCOVE
            : index == 0 ? RoomArchetypeId.HERO_SPINE_HUB
            : index == 1 || random.Next(0, 1) == 0 ? RoomArchetypeId.SKIRMISH
            : RoomArchetypeId.HERO_SPINE_HUB)];
    }

    /// <summary>Shares what the dens leave: none at the entrance, a big share in the vault.</summary>
    private int[] RoomLoot(int count, int budget, int denLoot, RandomStream random)
    {
        var vaultShare = _vaultMin + (random.NextDouble() * (_vaultMax - _vaultMin));
        var vault = (int)Math.Round(budget * vaultShare);
        return [0, .. Split(budget - denLoot - vault, count - 2, random), vault];
    }

    /// <summary>Splits an amount into uneven parts that add up to it exactly.</summary>
    private static int[] Split(int amount, int parts, RandomStream random)
    {
        var weights = Enumerable.Range(0, parts).Select(_ => random.Next(50, 150)).ToArray();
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

    // Leaves along the axis that joins the two plots and bends inside the second one, so it stays
    // inside those plots and crosses the lane between them only once.
    private Passage Connect(DungeonRoom from, DungeonRoom to)
    {
        var (start, end) = (from.Center, to.Center);
        var sideways = (start.X - 1) / _plot != (end.X - 1) / _plot;
        var corner = sideways ? new GridPoint(end.X, start.Y) : new GridPoint(start.X, end.Y);
        return new Passage(
            PassageKind.CORRIDOR, from.Index, to.Index, [.. Line(start, corner), .. Line(corner, end).Skip(1)]);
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
