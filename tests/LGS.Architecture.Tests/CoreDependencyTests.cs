namespace LGS.Architecture.Tests;

/// <summary>
/// Boundary tests for the Core isolation rule (ADR-0002): LGS.Core must never take
/// a dependency on an engine, rendering, audio, or input library.
/// </summary>
public sealed class CoreDependencyTests
{
    private static readonly string[] BannedAssemblyPrefixes =
    [
        "Godot",
        "UnityEngine",
        "Unity.",
        "Microsoft.Xna",
        "MonoGame",
        "OpenTK",
        "Silk.NET",
        "SDL",
        "NAudio",
        "SharpDX",
        "Veldrid",
        "SkiaSharp",
        "Raylib",
        "System.Drawing",
        "System.Windows.Forms",
        "System.Media",
        "System.Speech",
    ];

    private static readonly string[] BannedNamespacePrefixes =
    [
        "Godot",
        "UnityEngine",
        "Microsoft.Xna",
        "MonoGame",
        "OpenTK",
        "Silk.NET",
        "SDL2",
        "NAudio",
        "SharpDX",
        "Veldrid",
        "SkiaSharp",
        "Raylib",
        "System.Drawing",
        "System.Windows.Forms",
        "System.Media",
        "System.Speech",
    ];

    [Fact]
    public void Core_HasNoEngineRenderingAudioOrInputAssemblyReferences()
    {
        var referencedAssemblies = typeof(LGS.Core.CoreModule).Assembly
            .GetReferencedAssemblies()
            .Select(assembly => assembly.Name ?? string.Empty)
            .ToArray();

        var violations = referencedAssemblies
            .Where(name => BannedAssemblyPrefixes.Any(prefix =>
                name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            .ToArray();

        Assert.Empty(violations);
    }

    [Fact]
    public void Core_Sources_HaveNoEngineRenderingAudioOrInputNamespaces()
    {
        var repositoryRoot = RepositoryRoot();
        var coreSourceRoot = Path.Combine(repositoryRoot, "src", "LGS.Core");
        var violations = new List<string>();

        foreach (var file in Directory.EnumerateFiles(coreSourceRoot, "*.cs", SearchOption.AllDirectories))
        {
            foreach (var line in File.ReadLines(file))
            {
                var trimmed = line.TrimStart();
                var isUsingDirective =
                    trimmed.StartsWith("using ", StringComparison.Ordinal) ||
                    trimmed.StartsWith("global using ", StringComparison.Ordinal);

                if (!isUsingDirective)
                {
                    continue;
                }

                if (BannedNamespacePrefixes.Any(prefix =>
                        trimmed.Contains(prefix, StringComparison.Ordinal)))
                {
                    violations.Add(
                        $"{Path.GetRelativePath(repositoryRoot, file)}: {trimmed.TrimEnd()}");
                }
            }
        }

        Assert.Empty(violations);
    }

    private static string RepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "LootGoblinsStash.sln")))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        throw new InvalidOperationException(
            $"Repository root (LootGoblinsStash.sln) not found above {AppContext.BaseDirectory}.");
    }
}
