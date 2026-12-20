using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace DialogKit.Core;

/// <summary>
/// <see cref="ILocalizer"/> without translations: returns <see cref="LocalizedText.Fallback"/> and replaces
/// <c>{name}</c> placeholders from the arguments (unknown placeholders are kept). The default when a game has no
/// translation table; it lives in Core because Core must not depend on the Localization layer.
/// </summary>
public sealed partial class PassThroughLocalizer : ILocalizer
{
    [GeneratedRegex(@"\{([^{}]+)\}", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PlaceholderRegex();

    /// <inheritdoc />
    public string Translate(LocalizedText text, string locale, IReadOnlyDictionary<string, object?>? args = null) =>
        args is null ? text.Fallback : PlaceholderRegex().Replace(text.Fallback, m =>
            args.TryGetValue(m.Groups[1].Value, out var value) ? Convert.ToString(value, CultureInfo.InvariantCulture) ?? "" : m.Value);

    /// <inheritdoc />
    public bool HasKey(string key, string locale) => false;
}
