using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace DialogKit.Tests.Guards;

/// <summary>Architecture rules enforced as tests: pure layers stay Godot-free and nothing names a specific game.</summary>
public partial class LayerGuardTests
{
    private static readonly string[] PureLayers = { "Core", "Serialization", "Localization", "Ai", "Authoring", "Mcp" };

    internal static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "project.godot"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("project.godot not found above " + AppContext.BaseDirectory);
    }

    [Theory]
    [MemberData(nameof(Layers))]
    public void PureLayerHasNoGodotDependency(string layer)
    {
        var folder = Path.Combine(RepoRoot(), "addons", "dialogkit", layer);
        if (!Directory.Exists(folder)) return;
        var offenders = Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Where(f => UsingGodot().IsMatch(File.ReadAllText(f)))
            .Select(f => Path.GetRelativePath(RepoRoot(), f))
            .ToList();
        Assert.True(offenders.Count == 0, "Godot used in pure layer: " + string.Join(", ", offenders));
    }

    public static TheoryData<string> Layers() => new(PureLayers);

    [Fact]
    public void NoGameSpecificReferences()
    {
        var root = RepoRoot();
        var banned = BannedNames();
        var dirs = new[] { "addons", "docs", "demo", "mcp-server", "tests" }.Select(d => Path.Combine(root, d)).Where(Directory.Exists);
        var offenders = dirs
            .SelectMany(d => Directory.EnumerateFiles(d, "*.*", SearchOption.AllDirectories))
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar)
                     && !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar))
            .Where(f => new[] { ".cs", ".md", ".json", ".tscn", ".cfg", ".csv", ".ps1" }.Contains(Path.GetExtension(f)))
            .Where(f => !f.EndsWith("LayerGuardTests.cs"))
            .Where(f => banned.IsMatch(File.ReadAllText(f)))
            .Select(f => Path.GetRelativePath(root, f))
            .ToList();
        Assert.True(offenders.Count == 0, "Game-specific reference in: " + string.Join(", ", offenders));
    }

    [GeneratedRegex(@"^\s*using\s+(static\s+)?Godot\b", RegexOptions.Multiline)]
    private static partial Regex UsingGodot();

    [GeneratedRegex(@"heroquest|delver|\bHQ[A-Z]", RegexOptions.IgnoreCase)]
    private static partial Regex BannedNames();
}
