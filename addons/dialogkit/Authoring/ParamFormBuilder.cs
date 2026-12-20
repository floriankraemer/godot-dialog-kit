using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using DialogKit.Core;

namespace DialogKit.Authoring;

/// <summary>One input of a generated parameter form.</summary>
public sealed record FieldDescriptor(
    string Name,
    ParamType Type,
    bool Required,
    object? Default,
    IReadOnlyList<string> Choices,
    string Description);

/// <summary>Builds form fields from a <see cref="ParamSchema"/> and converts between field text and typed values.</summary>
public static class ParamFormBuilder
{
    public static IReadOnlyList<FieldDescriptor> Fields(ParamSchema schema) =>
        schema.Params.Select(p => new FieldDescriptor(p.Name, p.Type, p.Required, p.Default, p.Choices, p.Description)).ToList();

    /// <summary>
    /// Converts text to the field's value: numbers (also integers) become <see cref="double"/> using the invariant
    /// culture, booleans <see cref="bool"/>, <see cref="ParamType.Any"/> is read as JSON. Empty text yields the default
    /// for optional fields.
    /// </summary>
    /// <exception cref="DialogException">Empty required input or text that does not fit the type.</exception>
    public static object? Parse(FieldDescriptor field, string raw)
    {
        raw ??= "";
        var empty = field.Type == ParamType.String ? raw.Length == 0 : string.IsNullOrWhiteSpace(raw);
        if (empty)
            return field.Required ? throw new DialogException($"Field '{field.Name}' is required.") : field.Default;

        var text = raw.Trim();
        return field.Type switch
        {
            ParamType.String => raw,
            ParamType.Number => ParseNumber(field, text),
            ParamType.Integer => ParseInteger(field, text),
            ParamType.Bool => bool.TryParse(text, out var b) ? b : throw Bad(field, "must be true or false"),
            ParamType.Enum => ParseChoice(field, text),
            ParamType.Any => ParseJson(field, text),
            _ => text,
        };
    }

    /// <summary>Converts a value to field text. The inverse of <see cref="Parse"/>.</summary>
    public static string Format(FieldDescriptor field, object? value) => value switch
    {
        null => "",
        string s when field.Type != ParamType.Any => s,
        bool b when field.Type != ParamType.Any => b ? "true" : "false",
        double d when field.Type != ParamType.Any => d.ToString("R", CultureInfo.InvariantCulture),
        _ when field.Type == ParamType.Any => JsonValues.ToNode(value)?.ToJsonString() ?? "null",
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "",
    };

    private static double ParseNumber(FieldDescriptor field, string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d)
            ? d
            : throw Bad(field, "must be a number (use '.' as decimal separator)");

    private static double ParseInteger(FieldDescriptor field, string text)
    {
        var d = ParseNumber(field, text);
#pragma warning disable S1244 // exact integrality test: a value is whole iff it equals its floor
        return d == Math.Floor(d) ? d : throw Bad(field, "must be a whole number");
#pragma warning restore S1244
    }

    private static string ParseChoice(FieldDescriptor field, string text) =>
        field.Choices.Count == 0 || field.Choices.Contains(text)
            ? text
            : throw Bad(field, $"must be one of: {string.Join(", ", field.Choices)}");

    private static object? ParseJson(FieldDescriptor field, string text)
    {
        try
        {
            return JsonValues.FromNode(JsonNode.Parse(text));
        }
        catch (JsonException ex)
        {
            throw new DialogException($"Field '{field.Name}' is not valid JSON: {ex.Message}", ex);
        }
    }

    private static DialogException Bad(FieldDescriptor field, string rule) => new($"Field '{field.Name}' {rule}.");
}
