using System.Buffers;
using System;
using System.Collections.Generic;

namespace DialogKit.Core;

/// <summary>
/// Default <see cref="IVoiceResolver"/>: builds candidate paths from a pattern and returns the first that exists.
/// Pattern tokens: <c>{locale}</c>, <c>{key}</c>, <c>{speaker}</c>, <c>{graph}</c>, <c>{node}</c>, <c>{option}</c>.
/// Locale order: the request locale, its language part ("de_AT" → "de"), then <c>fallbackLocale</c>.
/// Each candidate is tried with every extension unless the pattern already ends in one.
/// An explicit <see cref="VoiceRequest.Override"/> replaces the pattern (same tokens, same locale order).
/// An empty text key and no override resolves to null.
/// </summary>
public sealed class ConventionVoiceResolver : IVoiceResolver
{
    private static readonly SearchValues<char> LocaleSeparators = SearchValues.Create("_-");
    public const string DefaultPattern = "res://voice/{locale}/{key}";
    public static readonly IReadOnlyList<string> DefaultExtensions = new[] { ".ogg", ".wav", ".mp3" };

    private readonly Func<string, bool> _exists;

    /// <param name="exists">File probe (Godot: ResourceLoader.Exists / FileAccess.FileExists; tests: a set).</param>
    public ConventionVoiceResolver(Func<string, bool> exists, string pattern = DefaultPattern, string? fallbackLocale = null, IReadOnlyList<string>? extensions = null)
    {
        _exists = exists ?? throw new ArgumentNullException(nameof(exists));
        Pattern = pattern;
        FallbackLocale = fallbackLocale;
        Extensions = extensions ?? DefaultExtensions;
    }

    public string Pattern { get; }
    public string? FallbackLocale { get; }
    public IReadOnlyList<string> Extensions { get; }

    public string? Resolve(VoiceRequest request)
    {
        var pattern = request.Override ?? Pattern;
        if (request.Override is null && request.TextKey.Length == 0) return null;
        var hasExtension = HasExtension(pattern);
        var tried = new HashSet<string>(StringComparer.Ordinal);
        foreach (var locale in Locales(request.Locale))
        {
            var path = Fill(pattern, request, locale);
            if (hasExtension)
            {
                if (tried.Add(path) && _exists(path)) return path;
                continue;
            }
            foreach (var extension in Extensions)
            {
                var candidate = path + extension;
                if (tried.Add(candidate) && _exists(candidate)) return candidate;
            }
        }
        return null;
    }

    private IEnumerable<string> Locales(string locale)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        if (locale.Length > 0 && seen.Add(locale)) yield return locale;
        var cut = locale.AsSpan().IndexOfAny(LocaleSeparators);
        if (cut > 0 && seen.Add(locale[..cut])) yield return locale[..cut];
        if (!string.IsNullOrEmpty(FallbackLocale) && seen.Add(FallbackLocale)) yield return FallbackLocale;
        if (seen.Count == 0) yield return "";
    }

    /// <summary>True when the last path segment of the raw pattern ends in a file extension (tokens never contain a dot).</summary>
    private static bool HasExtension(string pattern)
    {
        var name = pattern[(pattern.LastIndexOf('/') + 1)..];
        var dot = name.LastIndexOf('.');
        return dot >= 0 && dot < name.Length - 1 && name.IndexOf('}', dot) < 0;
    }

    private static string Fill(string pattern, VoiceRequest r, string locale) => pattern
        .Replace("{locale}", locale)
        .Replace("{key}", r.TextKey)
        .Replace("{speaker}", r.SpeakerId)
        .Replace("{graph}", r.GraphId)
        .Replace("{node}", r.NodeId)
        .Replace("{option}", r.OptionId ?? "");
}
