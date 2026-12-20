using System.Buffers;
using System;
using System.Collections.Generic;
using System.IO;

namespace DialogKit.Mcp;

/// <summary>
/// <see cref="IProjectFiles"/> over a folder: <c>res://a/b.ogg</c> is <c>&lt;root&gt;/a/b.ogg</c>. Only plain relative segments are
/// accepted (no empty, '.', '..', ':' or backslash segments), and the resolved path must stay below the root.
/// Symbolic links and other reparse points are not followed out of the root.
/// </summary>
public sealed class FileSystemProjectFiles : IProjectFiles
{
    private static readonly SearchValues<char> InvalidSegmentChars = SearchValues.Create(":\\\0");
    public const string Scheme = "res://";

    private readonly string _root;

    public FileSystemProjectFiles(string root)
    {
        _root = Path.GetFullPath(root ?? throw new ArgumentNullException(nameof(root)));
    }

    public string Root => _root;

    public bool Exists(string resPath)
    {
        if (resPath is null || !resPath.StartsWith(Scheme, StringComparison.Ordinal)) return false;
        var segments = resPath[Scheme.Length..].Split('/');
        foreach (var s in segments)
            if (s.Length == 0 || s is "." or ".." || s.AsSpan().IndexOfAny(InvalidSegmentChars) >= 0) return false;
        var full = Path.GetFullPath(Path.Combine(_root, string.Join(Path.DirectorySeparatorChar, segments)));
        var rootWithSeparator = _root.EndsWith(Path.DirectorySeparatorChar) ? _root : _root + Path.DirectorySeparatorChar;
        if (!full.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            var info = new FileInfo(full);
            return info.Exists && !info.Attributes.HasFlag(FileAttributes.ReparsePoint);
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }
}

/// <summary><see cref="IProjectFiles"/> over a fixed set of paths (tests, previews without a project).</summary>
public sealed class InMemoryProjectFiles : IProjectFiles
{
    private readonly HashSet<string> _paths;

    public InMemoryProjectFiles(IEnumerable<string>? paths = null) => _paths = new HashSet<string>(paths ?? Array.Empty<string>(), StringComparer.Ordinal);

    public void Add(string resPath) => _paths.Add(resPath);

    public bool Exists(string resPath) => _paths.Contains(resPath);
}
