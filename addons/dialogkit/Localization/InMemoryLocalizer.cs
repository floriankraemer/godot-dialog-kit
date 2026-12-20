using System.Buffers;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using DialogKit.Core;

namespace DialogKit.Localization;

/// <summary>
/// <see cref="ILocalizer"/> backed by a <see cref="LocalizationTable"/>. Lookup order for a locale such as
/// <c>de_AT</c>: <c>de_AT</c>, then <c>de</c>, then the authored <see cref="LocalizedText.Fallback"/>.
/// Empty translations count as missing. Placeholders <c>{name}</c> are replaced from args; unknown ones are kept.
/// </summary>
public sealed partial class InMemoryLocalizer : ILocalizer
{
    private static readonly SearchValues<char> LocaleSeparators = SearchValues.Create("_-");
    [GeneratedRegex(@"\{([^{}]+)\}", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PlaceholderRegex();

    private readonly LocalizationTable _table;

    /// <summary>Creates a localizer over <paramref name="table"/>.</summary>
    public InMemoryLocalizer(LocalizationTable table)
    {
        _table = table;
    }

    /// <inheritdoc />
    public string Translate(LocalizedText text, string locale, IReadOnlyDictionary<string, object?>? args = null)
    {
        var translated = Lookup(text.Key, locale) ?? text.Fallback;
        return args is null ? translated : PlaceholderRegex().Replace(translated, m => Replacement(m, args));
    }

    /// <inheritdoc />
    public bool HasKey(string key, string locale) => Lookup(key, locale) is not null;

    /// <summary>The first non-empty translation along the locale chain, or null.</summary>
    private string? Lookup(string key, string locale)
    {
        if (key.Length == 0) return null;
        foreach (var candidate in LocaleChain(locale))
        {
            var found = _table.Find(candidate, key);
            if (!string.IsNullOrEmpty(found)) return found;
        }
        return null;
    }

    /// <summary>The locale itself followed by its progressively shorter base locales (<c>zh_Hant_TW</c>, <c>zh_Hant</c>, <c>zh</c>).</summary>
    private static IEnumerable<string> LocaleChain(string locale)
    {
        var current = locale;
        while (current.Length > 0)
        {
            yield return current;
            var cut = current.AsSpan().LastIndexOfAny(LocaleSeparators);
            if (cut < 0) yield break;
            current = current[..cut];
        }
    }

    private static string Replacement(Match match, IReadOnlyDictionary<string, object?> args) =>
        args.TryGetValue(match.Groups[1].Value, out var value)
            ? Convert.ToString(value, CultureInfo.InvariantCulture) ?? ""
            : match.Value;
}
