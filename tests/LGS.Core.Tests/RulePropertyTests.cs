using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Core.Tests;

/// <summary>Checks promises that must hold for any input. Seeds are fixed, so runs repeat exactly.</summary>
public sealed class RulePropertyTests
{
    private const int Cases = 2000;

    private static readonly string DataRoot = Path.Combine(RepoPaths.Root(), "data");
    private static readonly Tuning Balance =
        TuningLoader.LoadFromFile(Path.Combine(DataRoot, "tuning", "balance.json"));
    private static readonly CatalogBundle Catalog = CatalogLoader.LoadFromDirectory(DataRoot);
    private static readonly GoblinVariantDef[] Variants = [.. Catalog.GoblinVariants.Values];
    private static readonly ItemDef[] Items = [.. Catalog.Items.Values.OrderBy(item => item.Id, StringComparer.Ordinal)];

    [Fact]
    public void MoreWeight_IsNeverFasterOrQuieterOrLessTiring()
    {
        var rules = new LoadRules(Balance);
        var previous = rules.Evaluate(0, 1);

        for (var step = 1; step <= 3000; step++)
        {
            var next = rules.Evaluate(step / 1000.0, 1);
            Assert.True(next.SpeedPct <= previous.SpeedPct, $"L={next.Ratio}: speed rose.");
            Assert.True(next.BaseNoiseM >= previous.BaseNoiseM, $"L={next.Ratio}: noise fell.");
            Assert.True(next.StaminaDrainMult >= previous.StaminaDrainMult, $"L={next.Ratio}: stamina drain fell.");
            Assert.True(next.Tier >= previous.Tier, $"L={next.Ratio}: tier fell.");
            Assert.True(previous.CanSprint || !next.CanSprint, $"L={next.Ratio}: sprint came back.");
            Assert.True(next.SpeedPct > 0);
            previous = next;
        }
    }

    [Fact]
    public void TearChance_StaysInLimits_AndRisesWithLoadWearAndSharpItems()
    {
        var rules = new SeamTearRules(Balance);
        var random = new Random(801);

        for (var i = 0; i < Cases; i++)
        {
            var ratio = random.NextDouble() * 3;
            var durability = random.NextDouble() * 1.5;
            var sharp = random.NextDouble() * 0.3;
            var chance = rules.Probability(ratio, durability, sharp);

            Assert.True(chance is 0 or (>= 0.05 and <= 0.85), $"L={ratio}: chance {chance}.");
            Assert.Equal(ratio <= 1.35, chance == 0);
            Assert.True(rules.Probability(ratio + 0.1, durability, sharp) >= chance);
            Assert.True(rules.Probability(ratio, durability * 0.9, sharp) >= chance);
            Assert.True(rules.Probability(ratio, durability, sharp + 0.1) >= chance);
        }
    }

    [Fact]
    public void SackContacts_IgnoreItemOrderAndPosition()
    {
        var resolver = new SackContactResolver(Balance);
        var random = new Random(802);

        for (var i = 0; i < Cases / 4; i++)
        {
            var sack = RandomSack(random);
            var shuffled = sack.ToArray();
            random.Shuffle(shuffled);
            var moved = sack
                .Select(item => item with { Origin = new GridPoint(item.Origin.X + 7, item.Origin.Y + 3) })
                .ToArray();
            var expected = resolver.Resolve(sack);

            Assert.Equal(expected.TotalClink, resolver.Resolve(shuffled).TotalClink);
            Assert.Equal(expected.UnpaddedContacts.Count, resolver.Resolve(shuffled).UnpaddedContacts.Count);
            Assert.Equal(expected.UnpaddedContacts, resolver.Resolve(moved).UnpaddedContacts);
        }
    }

    [Fact]
    public void AddingAPad_NeverAddsNoise()
    {
        var resolver = new SackContactResolver(Balance);
        var random = new Random(803);

        for (var i = 0; i < Cases / 4; i++)
        {
            var sack = RandomSack(random);
            var without = sack.Where(item => !item.IsPad).ToArray();

            // Only what cloth silences completely may clink less.
            var most = resolver.Resolve(without).TotalClink;
            var least = most - without.Where(item => item.SilentInCloth).Sum(item => item.Clink);
            Assert.InRange(resolver.Resolve(sack).TotalClink, least, most);
            Assert.True(
                resolver.Resolve(sack).UnpaddedContacts.Count <= resolver.Resolve(without).UnpaddedContacts.Count);
        }
    }

    [Fact]
    public void Noise_RisesFromStillToSprint_ForEveryVariant()
    {
        var resolver = new SackContactResolver(Balance);
        var noise = new NoiseRules(Balance);
        var load = new LoadRules(Balance);
        var random = new Random(804);

        for (var i = 0; i < Cases / 4; i++)
        {
            var variant = Variants[random.Next(Variants.Length)];
            var sack = resolver.Resolve(RandomSack(random));
            var profile = load.Evaluate(random.NextDouble() * 2 * variant.SafeLoadKg, variant.SafeLoadKg);
            var radii = Enum.GetValues<Stance>()
                .Select(stance => noise.RadiusM(profile, sack, variant, stance))
                .ToArray();

            Assert.Equal(0, radii[0]);
            Assert.True(radii[0] < radii[1] && radii[1] < radii[2] && radii[2] < radii[3]);
        }
    }

    [Fact]
    public void LootValue_IsNeverNegative_AndTaxNeverAddsGold()
    {
        var rules = new ValuationRules(Balance);
        var random = new Random(805);

        for (var i = 0; i < Cases; i++)
        {
            var loot = Enumerable.Range(0, random.Next(12)).Select(_ => RandomLoot(random)).ToArray();
            var status = new TaxStatus(random.Next(2) == 0, random.Next(2) == 0, random.Next(4) == 0);
            var value = rules.Extract(loot, status);
            var more = rules.Extract([.. loot, RandomLoot(random)], status);

            Assert.InRange(value.TaxRate, 0, 0.15);
            Assert.InRange(value.NetGP, 0, value.GrossGP + 1e-6);
            Assert.True(more.NetGP >= value.NetGP);
        }
    }

    [Fact]
    public void Heat_StaysInLimits_AndNeverFallsAfterARun()
    {
        var rules = new HeatRules(Balance);
        var random = new Random(806);

        for (var i = 0; i < Cases; i++)
        {
            var before = random.NextDouble() * 100;
            var net = random.Next(20_000);
            var royal = random.Next(6);
            var unseen = rules.AfterExtraction(before, net, royal, spotted: false);

            Assert.InRange(unseen, before, 100);
            Assert.InRange(rules.AfterExtraction(before, net, royal, spotted: true), unseen, 100);
        }
    }

    [Fact]
    public void Detection_RisesWithLevelLightAndCloseness_AndMeterStaysInLimits()
    {
        var rules = new DetectionRules(Balance);
        var random = new Random(807);

        for (var i = 0; i < Cases; i++)
        {
            var level = random.Next(1, 20);
            var light = (TileLight)random.Next(3);
            var zone = (ViewZone)random.Next(3);
            var visibility = DetectionRules.Visibility(
                Variants[random.Next(Variants.Length)], (Posture)random.Next(3));
            var distance = random.NextDouble() * 30;
            var sight = rules.SightPerSecond(level, zone, light, visibility, distance);

            Assert.True(rules.SightPerSecond(level + 1, zone, light, visibility, distance) >= sight);
            Assert.True(rules.SightPerSecond(level, zone, light, visibility, distance + 1) <= sight);
            Assert.True(rules.SightPerSecond(level, zone, TileLight.TORCHLIT, visibility, distance) >= sight);
            Assert.InRange(rules.Step(random.NextDouble() * 100, sight, random.NextDouble() * 5), 0, 100);

            var noise = random.NextDouble() * 30;
            if (rules.Hears(level, noise, distance, blocked: true))
            {
                Assert.True(rules.Hears(level, noise, distance, blocked: false));
                Assert.True(rules.Hears(level + 1, noise, distance, blocked: true));
            }
        }
    }

    /// <summary>Fills a 7x6 sack with real items wherever they fit.</summary>
    private static PackedItem[] RandomSack(Random random)
    {
        const int width = 7;
        const int height = 6;
        var used = new bool[width, height];
        var sack = new List<PackedItem>();

        for (var attempt = 0; attempt < 40; attempt++)
        {
            var def = Items[random.Next(Items.Length)];
            var rotation = def.Rotatable ? 90 * random.Next(4) : 0;
            var origin = new GridPoint(random.Next(width), random.Next(height));
            var item = PackedItem.From(def, new ItemInstance($"i{attempt}", def.Id)
            {
                Placement = new Placement(origin, rotation, false),
            });
            var cells = (
                from x in Enumerable.Range(origin.X, item.Footprint.Width)
                from y in Enumerable.Range(origin.Y, item.Footprint.Height)
                select (x, y)).ToArray();

            if (cells.Any(cell => cell.x >= width || cell.y >= height || used[cell.x, cell.y]))
            {
                continue;
            }

            foreach (var (x, y) in cells)
            {
                used[x, y] = true;
            }

            sack.Add(item);
        }

        return [.. sack];
    }

    private static LootItem RandomLoot(Random random)
    {
        var def = Items[random.Next(Items.Length)];
        int? affix = random.Next(2) == 0 ? null : random.Next(1, 4);
        return new LootItem(def, new ItemInstance("loot", def.Id, (ConditionTier)random.Next(4))
        {
            StackUnits = random.Next(1, (def.Stack?.MaxUnits ?? 1) + 1),
            AffixTier = affix,
            Identified = random.Next(2) == 0,
            CurseState = def.Curse is null ? null : new CurseState(random.Next(2) == 0, []),
        });
    }
}
