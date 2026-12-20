using System;
using System.Collections;
using System.Globalization;

namespace DialogKit.Core;

/// <summary>Comparison operators shared by conditions and the runtime.</summary>
public static class Comparison
{
    /// <summary>
    /// Applies <c>&lt; &lt;= == != &gt;= &gt;</c>. Numeric when both sides are numbers (or numeric strings),
    /// otherwise ordinal equality for ==/!= and false for the ordering operators.
    /// </summary>
    public static bool Apply(string op, object? left, object? right)
    {
        if (op is not ("<" or "<=" or "==" or "!=" or ">=" or ">"))
            throw new DialogException($"Unknown comparison operator '{op}'.");

#pragma warning disable S1244 // exact numeric ==/!= is the authored comparison semantics (and must stay backward compatible)
        if (TryNumber(left, out var l) && TryNumber(right, out var r))
            return op switch
            {
                "<" => l < r,
                "<=" => l <= r,
                "==" => l == r,
                "!=" => l != r,
                ">=" => l >= r,
                _ => l > r,
            };
#pragma warning restore S1244

        var equal = left is string ls && right is string rs ? string.Equals(ls, rs, StringComparison.Ordinal) : Equals(left, right);
        return op switch { "==" => equal, "!=" => !equal, _ => false };
    }

    private static bool TryNumber(object? v, out double number)
    {
        switch (v)
        {
            case double d: number = d; return true;
            case string s: return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out number);
            default: number = 0; return false;
        }
    }
}

/// <summary>Resolves the owner part of a <see cref="VariableKey"/> for a scope.</summary>
public static class VariableOwners
{
    public static string Resolve(VariableScope scope, DialogContext context) => scope switch
    {
        VariableScope.Global => "",
        VariableScope.Player => context.PlayerId,
        VariableScope.Character => $"{context.PlayerId}/{context.Character?.Id ?? ""}",
        VariableScope.Dialog => context.SessionId,
        _ => throw new DialogException($"Unknown variable scope {scope}."),
    };
}

/// <summary>Parses scope names used in content ("global", "player", "character", "dialog").</summary>
public static class VariableScopes
{
    /// <summary>Empty text means <see cref="VariableScope.Dialog"/>.</summary>
    public static VariableScope Parse(string text) => text.ToLowerInvariant() switch
    {
        "global" => VariableScope.Global,
        "player" => VariableScope.Player,
        "character" => VariableScope.Character,
        "dialog" or "" => VariableScope.Dialog,
        _ => throw new DialogException($"Unknown variable scope '{text}'. Use global, player, character or dialog."),
    };
}

/// <summary>Defines which values count as "set" for flag checks.</summary>
public static class Truthiness
{
    public static bool IsTruthy(object? value) => value switch
    {
        null => false,
        bool b => b,
        double d => d != 0,
        string s => s.Length > 0,
        IEnumerable e => e.GetEnumerator().MoveNext(),
        _ => true,
    };
}
