using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using DialogKit.Core;

namespace DialogKit.Serialization;

/// <summary>
/// JSON form of <see cref="DialogSaveData"/>: indented, with a fixed key order and sorted entries, so the same state
/// always gives the same text. The document starts with <c>"format": 1</c>. Variable numbers keep their kind:
/// <c>3</c> reads back as long, <c>3.0</c> as double.
/// </summary>
public static class DialogSaveJson
{
    private static readonly SearchValues<char> FloatMarkers = SearchValues.Create(".eE");
    /// <exception cref="ArgumentException">A variable value is not null, bool, long, double or string, or a number is not finite.</exception>
    public static string Write(DialogSaveData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var buffer = new ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            w.WriteStartObject();
            w.WriteNumber("format", data.Format);
            if (data.Standing is { } st) WriteStanding(w, st);
            if (data.Quests is { } q) WriteQuests(w, q);
            if (data.Variables is { } v) WriteVariables(w, v);
            if (data.Visits is { } vi) WriteVisits(w, vi);
            if (data.Sessions.Count > 0)
            {
                w.WriteStartArray("sessions");
                foreach (var s in data.Sessions) WriteSnapshot(w, s);
                w.WriteEndArray();
            }
            if (data.SkippedParts.Count > 0)
            {
                w.WriteStartArray("skipped");
                foreach (var s in data.SkippedParts) w.WriteStringValue(s);
                w.WriteEndArray();
            }
            w.WriteEndObject();
        }
        return System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <exception cref="DialogFormatException">The text is not valid save data, or its format is newer than this version reads.</exception>
    public static DialogSaveData Read(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch (JsonException e) { throw new DialogFormatException("$", "Not valid JSON: " + e.Message); }
        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) throw new DialogFormatException("$", "Expected an object.");
            if (!root.TryGetProperty("format", out var f) || f.ValueKind != JsonValueKind.Number || !f.TryGetInt32(out var format))
                throw new DialogFormatException("$.format", "Missing or not an integer.");
            if (format > DialogSaveData.CurrentFormat)
                throw new DialogFormatException("$.format", $"Save data format {format} is newer than this version reads (format {DialogSaveData.CurrentFormat}). Update DialogKit.");
            if (format < 1) throw new DialogFormatException("$.format", "Format must be 1 or higher.");

            return new DialogSaveData
            {
                Format = format,
                Standing = Part(root, "standing", ReadStanding),
                Quests = Part(root, "quests", ReadQuests),
                Variables = root.TryGetProperty("variables", out var vars) ? ReadVariables(vars, "$.variables") : null,
                Visits = Part(root, "visits", ReadVisits),
                Sessions = root.TryGetProperty("sessions", out var ss) ? List(ss, "$.sessions", ReadSnapshot) : Array.Empty<DialogSnapshot>(),
                SkippedParts = root.TryGetProperty("skipped", out var sk) ? List(sk, "$.skipped", (e, p) => Str(e, p)) : Array.Empty<string>(),
            };
        }
    }

    // ---- writing

    private static void WriteStanding(Utf8JsonWriter w, StandingSaveData d)
    {
        w.WriteStartObject("standing");
        WriteStandingList(w, "characters", d.Characters);
        WriteStandingList(w, "factions", d.Factions);
        w.WriteEndObject();
    }

    private static void WriteStandingList(Utf8JsonWriter w, string name, IReadOnlyList<StandingValue> items)
    {
        w.WriteStartArray(name);
        foreach (var i in items)
        {
            w.WriteStartObject();
            w.WriteString("player", i.PlayerId);
            w.WriteString("id", i.Id);
            WriteDouble(w, "value", i.Value);
            w.WriteEndObject();
        }
        w.WriteEndArray();
    }

    private static void WriteQuests(Utf8JsonWriter w, QuestSaveData d)
    {
        w.WriteStartObject("quests");
        w.WriteStartArray("states");
        foreach (var s in d.States)
        {
            w.WriteStartObject();
            w.WriteString("player", s.PlayerId);
            w.WriteString("quest", s.QuestId);
            w.WriteString("state", s.State.ToString());
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteStartArray("objectives");
        foreach (var o in d.Objectives)
        {
            w.WriteStartObject();
            w.WriteString("player", o.PlayerId);
            w.WriteString("quest", o.QuestId);
            w.WriteString("objective", o.ObjectiveId);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteEndObject();
    }

    private static void WriteVariables(Utf8JsonWriter w, VariableSaveData d)
    {
        w.WriteStartArray("variables");
        foreach (var e in d.Entries)
        {
            var value = SaveValues.Normalize(e.Value, $"Variable {e.Scope}/{e.Owner}/{e.Name}");
            w.WriteStartObject();
            w.WriteString("scope", e.Scope.ToString());
            w.WriteString("owner", e.Owner);
            w.WriteString("name", e.Name);
            switch (value)
            {
                case null: w.WriteNull("value"); break;
                case bool b: w.WriteBoolean("value", b); break;
                case long l: w.WriteNumber("value", l); break;
                case double x: WriteDouble(w, "value", x); break;
                case string s: w.WriteString("value", s); break;
            }
            w.WriteEndObject();
        }
        w.WriteEndArray();
    }

    private static void WriteVisits(Utf8JsonWriter w, VisitSaveData d)
    {
        w.WriteStartObject("visits");
        w.WriteStartArray("nodes");
        foreach (var n in d.Nodes)
        {
            w.WriteStartObject();
            w.WriteString("player", n.PlayerId);
            w.WriteString("graph", n.GraphId);
            w.WriteString("node", n.NodeId);
            w.WriteNumber("count", n.Count);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteStartArray("options");
        foreach (var o in d.Options)
        {
            w.WriteStartObject();
            w.WriteString("player", o.PlayerId);
            w.WriteString("graph", o.GraphId);
            w.WriteString("option", o.OptionId);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteEndObject();
    }

    private static void WriteSnapshot(Utf8JsonWriter w, DialogSnapshot s)
    {
        w.WriteStartObject();
        w.WriteString("sessionId", s.SessionId);
        w.WriteString("playerId", s.PlayerId);
        w.WriteString("graphId", s.GraphId);
        if (s.CharacterId is not null) w.WriteString("characterId", s.CharacterId);
        if (s.NodeId is not null) w.WriteString("nodeId", s.NodeId);
        w.WriteString("locale", s.Locale);
        w.WriteStartArray("transcript");
        foreach (var t in s.Transcript)
        {
            w.WriteStartObject();
            w.WriteString("speaker", t.SpeakerId);
            w.WriteString("text", t.Text);
            w.WriteString("node", t.NodeId);
            if (t.OptionId is not null) w.WriteString("option", t.OptionId);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        if (s.CurrentGeneratedText is not null) w.WriteString("generatedText", s.CurrentGeneratedText);
        if (s.Outcome is not null) w.WriteString("outcome", s.Outcome);
        w.WriteEndObject();
    }

    /// <summary>Writes a double so that it reads back as a double ("3.0", not "3").</summary>
    private static void WriteDouble(Utf8JsonWriter w, string name, double value)
    {
        if (!double.IsFinite(value)) throw new ArgumentException($"{name}: {value} cannot be saved; only finite numbers are supported.");
        var text = value.ToString("R", CultureInfo.InvariantCulture);
        if (text.AsSpan().IndexOfAny(FloatMarkers) < 0) text += ".0";
        w.WritePropertyName(name);
        w.WriteRawValue(text);
    }

    // ---- reading

    private static T? Part<T>(JsonElement root, string name, Func<JsonElement, string, T> read) where T : class =>
        root.TryGetProperty(name, out var e) ? read(e, "$." + name) : null;

    private static StandingSaveData ReadStanding(JsonElement e, string path)
    {
        Obj(e, path);
        return new StandingSaveData(
            List(Req(e, "characters", path), path + ".characters", ReadStandingValue),
            List(Req(e, "factions", path), path + ".factions", ReadStandingValue));
    }

    private static StandingValue ReadStandingValue(JsonElement e, string path)
    {
        Obj(e, path);
        return new StandingValue(Str(Req(e, "player", path), path + ".player"), Str(Req(e, "id", path), path + ".id"), Dbl(Req(e, "value", path), path + ".value"));
    }

    private static QuestSaveData ReadQuests(JsonElement e, string path)
    {
        Obj(e, path);
        return new QuestSaveData(
            List(Req(e, "states", path), path + ".states", ReadQuestState),
            List(Req(e, "objectives", path), path + ".objectives", (o, p) =>
            {
                Obj(o, p);
                return new QuestObjectiveEntry(Str(Req(o, "player", p), p + ".player"), Str(Req(o, "quest", p), p + ".quest"), Str(Req(o, "objective", p), p + ".objective"));
            }));
    }

    private static QuestStateEntry ReadQuestState(JsonElement e, string path)
    {
        Obj(e, path);
        var name = Str(Req(e, "state", path), path + ".state");
        if (!Enum.TryParse<QuestState>(name, false, out var state) || !Enum.IsDefined(state))
            throw new DialogFormatException(path + ".state", $"Unknown quest state '{name}'.");
        return new QuestStateEntry(Str(Req(e, "player", path), path + ".player"), Str(Req(e, "quest", path), path + ".quest"), state);
    }

    private static VariableSaveData ReadVariables(JsonElement e, string path) =>
        new(List(e, path, (o, p) =>
        {
            Obj(o, p);
            var scopeName = Str(Req(o, "scope", p), p + ".scope");
            if (!Enum.TryParse<VariableScope>(scopeName, false, out var scope) || !Enum.IsDefined(scope))
                throw new DialogFormatException(p + ".scope", $"Unknown variable scope '{scopeName}'.");
            return new VariableEntry(scope, Str(Req(o, "owner", p), p + ".owner"), Str(Req(o, "name", p), p + ".name"), ReadValue(Req(o, "value", p), p + ".value"));
        }));

    private static object? ReadValue(JsonElement e, string path) => e.ValueKind switch
    {
        JsonValueKind.Null => null,
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.String => e.GetString(),
        JsonValueKind.Number => ReadNumber(e),
        _ => throw new DialogFormatException(path, "Variable values must be null, true/false, a number or a string."),
    };

    private static object ReadNumber(JsonElement e)
    {
        var raw = e.GetRawText();
        var isInteger = raw.AsSpan().IndexOfAny(FloatMarkers) < 0;
        if (isInteger && long.TryParse(raw, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var l)) return l;
        return e.GetDouble();
    }

    private static VisitSaveData ReadVisits(JsonElement e, string path)
    {
        Obj(e, path);
        return new VisitSaveData(
            List(Req(e, "nodes", path), path + ".nodes", (o, p) =>
            {
                Obj(o, p);
                var count = Req(o, "count", p);
                if (count.ValueKind != JsonValueKind.Number || !count.TryGetInt32(out var n) || n < 0) throw new DialogFormatException(p + ".count", "Expected a non-negative integer.");
                return new NodeVisitEntry(Str(Req(o, "player", p), p + ".player"), Str(Req(o, "graph", p), p + ".graph"), Str(Req(o, "node", p), p + ".node"), n);
            }),
            List(Req(e, "options", path), path + ".options", (o, p) =>
            {
                Obj(o, p);
                return new ChosenOptionEntry(Str(Req(o, "player", p), p + ".player"), Str(Req(o, "graph", p), p + ".graph"), Str(Req(o, "option", p), p + ".option"));
            }));
    }

    private static DialogSnapshot ReadSnapshot(JsonElement e, string path)
    {
        Obj(e, path);
        return new DialogSnapshot(
            Str(Req(e, "sessionId", path), path + ".sessionId"),
            Str(Req(e, "playerId", path), path + ".playerId"),
            Str(Req(e, "graphId", path), path + ".graphId"),
            OptStr(e, "characterId", path),
            OptStr(e, "nodeId", path),
            Str(Req(e, "locale", path), path + ".locale"),
            List(Req(e, "transcript", path), path + ".transcript", (t, p) =>
            {
                Obj(t, p);
                return new TranscriptEntry(Str(Req(t, "speaker", p), p + ".speaker"), Str(Req(t, "text", p), p + ".text"), Str(Req(t, "node", p), p + ".node"), OptStr(t, "option", p));
            }),
            OptStr(e, "generatedText", path),
            OptStr(e, "outcome", path));
    }

    private static void Obj(JsonElement e, string path)
    {
        if (e.ValueKind != JsonValueKind.Object) throw new DialogFormatException(path, "Expected an object.");
    }

    private static JsonElement Req(JsonElement o, string name, string path) =>
        o.TryGetProperty(name, out var v) ? v : throw new DialogFormatException(path + "." + name, "Missing.");

    private static string Str(JsonElement e, string path) =>
        e.ValueKind == JsonValueKind.String ? e.GetString()! : throw new DialogFormatException(path, "Expected a string.");

    private static string? OptStr(JsonElement o, string name, string path) =>
        !o.TryGetProperty(name, out var v) || v.ValueKind == JsonValueKind.Null ? null : Str(v, path + "." + name);

    private static double Dbl(JsonElement e, string path) =>
        e.ValueKind == JsonValueKind.Number ? e.GetDouble() : throw new DialogFormatException(path, "Expected a number.");

    private static List<T> List<T>(JsonElement e, string path, Func<JsonElement, string, T> read)
    {
        if (e.ValueKind != JsonValueKind.Array) throw new DialogFormatException(path, "Expected an array.");
        var result = new List<T>();
        var i = 0;
        foreach (var item in e.EnumerateArray()) result.Add(read(item, $"{path}[{i++}]"));
        return result;
    }
}
