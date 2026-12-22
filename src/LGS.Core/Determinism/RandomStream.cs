using System.Security.Cryptography;

namespace LGS.Core.Determinism;

/// <summary>
/// Seeded random numbers (SplitMix64). The same seed and stream name give the same numbers on
/// every platform and .NET version, which System.Random does not promise. Give each system its
/// own named stream, so that adding a roll to one never changes another.
/// </summary>
public sealed class RandomStream
{
    private const long SeedLimit = 1_000_000_000_000;

    private ulong _state;

    public RandomStream(long seed, string name)
    {
        // FNV-1a over the name, mixed with the seed.
        var hash = 14695981039346656037UL;
        foreach (var character in name)
        {
            hash = (hash ^ character) * 1099511628211UL;
        }

        _state = unchecked((ulong)seed) ^ hash;
        NextBits();
    }

    /// <summary>A new unpredictable seed for a fresh run, at most 12 digits so it is easy to share.</summary>
    public static long FreshSeed() =>
        (long)(BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(sizeof(ulong))) % SeedLimit);

    /// <summary>A whole number from min to max, both included.</summary>
    public int Next(int min, int max)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(min, max);
        var range = (ulong)((long)max - min + 1);
        return (int)(min + (long)Math.BigMul(NextBits(), range, out _));
    }

    /// <summary>A number in [0, 1).</summary>
    public double NextDouble() => (NextBits() >> 11) * (1.0 / (1UL << 53));

    public void Shuffle<T>(T[] values)
    {
        for (var i = values.Length - 1; i > 0; i--)
        {
            var j = Next(0, i);
            (values[i], values[j]) = (values[j], values[i]);
        }
    }

    private ulong NextBits()
    {
        unchecked
        {
            _state += 0x9E3779B97F4A7C15UL;
            var mixed = _state;
            mixed = (mixed ^ (mixed >> 30)) * 0xBF58476D1CE4E5B9UL;
            mixed = (mixed ^ (mixed >> 27)) * 0x94D049BB133111EBUL;
            return mixed ^ (mixed >> 31);
        }
    }
}
