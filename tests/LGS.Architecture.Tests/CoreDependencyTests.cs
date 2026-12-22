using System.Text.Json;
using System.Text.RegularExpressions;

namespace LGS.Architecture.Tests;

/// <summary>
/// Boundary tests for the Core isolation rule (ADR-0001): LGS.Core must never take
/// a dependency on an engine, rendering, audio, or input library.
/// </summary>
public sealed class CoreDependencyTests
{
    private static readonly string[] BannedTokens =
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
        "SFML",
        "OpenAL",
        "GLFW",
        "ImGui",
        "Avalonia",
        "System.Drawing",
        "System.Windows.Forms",
        "System.Media",
        "System.Speech",
        "PresentationCore",
        "PresentationFramework",
        "WindowsBase",
    ];

    private static readonly string[] BannedNativeLibraries =
    [
        "openal",
        "sdl",
        "glfw",
        "gdi32",
        "winmm",
        "xinput",
    ];

    private static readonly string[] AllowedPackages = ["JsonSchema.Net"];

    [Fact]
    public void Core_HasNoEngineRenderingAudioOrInputAssemblyReferences()
    {
        var referencedAssemblies = typeof(LGS.Core.CoreModule).Assembly
            .GetReferencedAssemblies()
            .Select(assembly => assembly.Name ?? string.Empty)
            .ToArray();

        var violations = referencedAssemblies.Where(IsBannedToken).ToArray();

        Assert.Empty(violations);
    }

    [Fact]
    public void Core_Sources_HaveNoEngineRenderingAudioOrInputNamespaces()
    {
        var violations = CoreSourceFiles()
            .SelectMany(file => FindSourceViolations(File.ReadAllText(file))
                .Select(violation => $"{Path.GetRelativePath(RepositoryRoot(), file)}: {violation}"))
            .ToArray();

        Assert.Empty(violations);
    }

    [Fact]
    public void Core_Project_Only_Uses_Allowed_Packages()
    {
        var csproj = File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "LGS.Core", "LGS.Core.csproj"));

        var packages = Regex.Matches(csproj, @"<PackageReference\s+Include=""([^""]+)""")
            .Select(match => match.Groups[1].Value)
            .ToArray();

        Assert.Empty(packages.Where(package => !AllowedPackages.Contains(package, StringComparer.Ordinal)));
        Assert.False(csproj.Contains("<ProjectReference", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Restored_Dependencies_HaveNoBannedEnginePackages()
    {
        var assetsPath = Path.Combine(RepositoryRoot(), "src", "LGS.Core", "obj", "project.assets.json");
        Assert.True(File.Exists(assetsPath), $"Restore LGS.Core first; missing {assetsPath}.");

        using var document = JsonDocument.Parse(File.ReadAllText(assetsPath));
        Assert.True(document.RootElement.TryGetProperty("libraries", out var libraries));

        var violations = libraries.EnumerateObject()
            .Select(library => library.Name.Split('/')[0])
            .Where(IsBannedToken)
            .ToArray();

        Assert.Empty(violations);
    }

    [Fact]
    public void DirectoryBuildProps_HasNoBannedEngineReferences()
    {
        var props = File.ReadAllText(Path.Combine(RepositoryRoot(), "Directory.Build.props"));

        Assert.Empty(FindSourceViolations(props));
    }

    [Theory]
    [InlineData("using Godot;", true)]
    [InlineData("namespace Godot;", true)]
    [InlineData("var node = Godot.Node.New();", true)]
    [InlineData("[DllImport(\"openal32\")]", true)]
    [InlineData("using System.Text.Json;", false)]
    [InlineData("// Godot is not allowed here", false)]
    public void Matcher_DetectsBannedReferences(string source, bool expected)
    {
        var violations = FindSourceViolations(source);

        Assert.Equal(expected, violations.Count > 0);
    }

    internal static IReadOnlyList<string> FindSourceViolations(string source)
    {
        var violations = new List<string>();
        var withoutBlockComments = Regex.Replace(source, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
        var lineNumber = 0;

        foreach (var rawLine in withoutBlockComments.Split('\n'))
        {
            lineNumber++;
            var line = rawLine;
            var commentIndex = line.IndexOf("//", StringComparison.Ordinal);
            if (commentIndex >= 0)
            {
                line = line[..commentIndex];
            }

            foreach (var token in BannedTokens)
            {
                var pattern = $@"(?<![\w]){Regex.Escape(token)}(?![\w])";
                if (Regex.IsMatch(line, pattern, RegexOptions.IgnoreCase))
                {
                    violations.Add($"line {lineNumber}: banned token '{token}'");
                }
            }

            foreach (Match match in Regex.Matches(line, @"(?:DllImport|LibraryImport)\s*\(\s*""([^""]+)"""))
            {
                var native = match.Groups[1].Value;
                if (BannedNativeLibraries.Any(library =>
                        native.Contains(library, StringComparison.OrdinalIgnoreCase)))
                {
                    violations.Add($"line {lineNumber}: banned native library '{native}'");
                }
            }
        }

        return violations;
    }

    private static bool IsBannedToken(string value) =>
        BannedTokens.Any(token => value.StartsWith(token, StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<string> CoreSourceFiles()
    {
        var root = Path.Combine(RepositoryRoot(), "src", "LGS.Core");
        return Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(file =>
                !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) &&
                !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase));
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
