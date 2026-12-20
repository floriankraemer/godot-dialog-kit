using System;
using System.Linq;
using System.Text;

namespace DialogKit.Localization;

/// <summary>Writes a <see cref="LocalizationTable"/> as Godot's translation CSV. Keys are sorted ordinally.</summary>
public static class CsvLocalizationWriter
{
    private static readonly string[] HeaderKeys = { "keys" };

    /// <summary>Returns CSV text with a header row, one row per key and a trailing newline.</summary>
    public static string Write(LocalizationTable table)
    {
        var sb = new StringBuilder();
        sb.Append(CsvCodec.FormatRow(HeaderKeys.Concat(table.Locales))).Append('\n');
        foreach (var key in table.Keys)
        {
            var cells = table.Locales.Select(locale => table.Find(locale, key) ?? "");
            sb.Append(CsvCodec.FormatRow(new[] { key }.Concat(cells))).Append('\n');
        }
        return sb.ToString();
    }
}
