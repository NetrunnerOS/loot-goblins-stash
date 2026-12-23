using System.Reflection;
using System.Runtime.CompilerServices;
using LGS.Core.Data;
using LGS.Core.Determinism;

namespace LGS.Core.Tests;

/// <summary>
/// Locks what later milestones build on: the public surface of LGS.Core and the tuning keys.
/// Tuning values stay free to change. To accept a deliberate change, run the tests once with
/// LGS_UPDATE_CONTRACTS=1 and commit the updated files in docs/contracts/. The golden seeds must never change.
/// </summary>
public sealed class ContractFreezeTests
{
    [Fact]
    public void PublicApi_MatchesFrozenContract() => AssertFrozen(
        "public-api.txt",
        typeof(CoreModule).Assembly.GetExportedTypes().SelectMany(Describe));

    [Fact]
    public void TuningKeys_MatchFrozenContract() => AssertFrozen(
        "tuning-keys.txt",
        TuningLoader.LoadFromFile(Path.Combine(RepoPaths.Root(), "data", "tuning", "balance.json")).Keys);

    [Fact]
    public void RandomStream_MatchesGoldenSeeds()
    {
        var lines = File.ReadAllLines(ContractPath("rng-golden-seeds.txt"));

        Assert.NotEmpty(lines);
        Assert.All(lines, line =>
        {
            var parts = line.Split(' ');
            var stream = new RandomStream(long.Parse(parts[0]), parts[1]);
            Assert.Equal(parts[2..].Select(int.Parse), Enumerable.Range(0, 8).Select(_ => stream.Next(1, 1_000_000)));
        });
    }

    private static string ContractPath(string fileName) =>
        Path.Combine(RepoPaths.Root(), "docs", "contracts", fileName);

    private static void AssertFrozen(string fileName, IEnumerable<string> lines)
    {
        var path = ContractPath(fileName);
        var actual = lines.Order(StringComparer.Ordinal).ToArray();

        if (Environment.GetEnvironmentVariable("LGS_UPDATE_CONTRACTS") == "1")
        {
            File.WriteAllText(path, string.Join('\n', actual) + "\n");
        }

        var frozen = File.ReadAllLines(path);
        Assert.True(
            frozen.SequenceEqual(actual),
            $"{fileName} changed.\nRemoved:\n  {string.Join("\n  ", frozen.Except(actual))}" +
            $"\nAdded:\n  {string.Join("\n  ", actual.Except(frozen))}");
    }

    private static IEnumerable<string> Describe(Type type)
    {
        const BindingFlags declared =
            BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var name = Name(type);

        if (type.IsEnum)
        {
            yield return $"{name} enum {string.Join(", ", Enum.GetNames(type).Select(
                value => $"{value}={Convert.ToInt32(Enum.Parse(type, value))}"))}";
            yield break;
        }

        yield return $"{name} type";

        foreach (var constructor in type.GetConstructors())
        {
            yield return $"{name} new({Parameters(constructor)})";
        }

        foreach (var property in type.GetProperties(declared))
        {
            var access = property.SetMethod?.IsPublic == true ? "get set" : "get";
            yield return $"{name}.{property.Name} {access} {Name(property.PropertyType)}";
        }

        foreach (var field in type.GetFields(declared))
        {
            yield return $"{name}.{field.Name} field {Name(field.FieldType)}";
        }

        foreach (var method in type.GetMethods(declared).Where(method =>
                     !method.IsSpecialName && !method.IsDefined(typeof(CompilerGeneratedAttribute))))
        {
            yield return $"{name}.{method.Name}({Parameters(method)}) {Name(method.ReturnType)}";
        }
    }

    private static string Parameters(MethodBase method) => string.Join(", ", method.GetParameters().Select(
        parameter => $"{Name(parameter.ParameterType)} {parameter.Name}{(parameter.IsOptional ? "?" : "")}"));

    private static string Name(Type type)
    {
        if (type.IsArray)
        {
            return $"{Name(type.GetElementType()!)}[]";
        }

        var name = (type.IsNested ? $"{type.DeclaringType!.Name}." : "") + type.Name.Split('`')[0];
        return type.IsGenericType
            ? $"{name}<{string.Join(", ", type.GetGenericArguments().Select(Name))}>"
            : name;
    }
}
