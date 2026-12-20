using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DialogKit.Serialization;

/// <summary>A JSON object paired with its path, with typed accessors that raise <see cref="DialogFormatException"/> carrying the path.</summary>
internal readonly struct JsonNodeReader
{
    private readonly JsonObject _obj;
    public string Path { get; }

    private JsonNodeReader(JsonObject obj, string path) { _obj = obj; Path = path; }

    public static JsonNodeReader Parse(string text)
    {
        JsonNode? root;
        try { root = JsonNode.Parse(text); }
        catch (JsonException e) { throw new DialogFormatException("$", "Invalid JSON: " + e.Message); }
        return Of(root, "$");
    }

    public static JsonNodeReader Of(JsonNode? node, string path) =>
        node is JsonObject o ? new JsonNodeReader(o, path) : throw new DialogFormatException(path, "Expected an object.");

    public string ChildPath(string key) => Path == "$" ? key : Path + "." + key;
    public static string IndexPath(string path, int i) => $"{path}[{i}]";

    public DialogFormatException Fail(string key, string message) => new(ChildPath(key), message);

    public bool Has(string key) => _obj.ContainsKey(key) && _obj[key] is not null;
    public JsonNode? Raw(string key) => _obj.TryGetPropertyValue(key, out var n) ? n : null;

    public string String(string key) => OptString(key) ?? throw Fail(key, "Required string is missing.");

    public string? OptString(string key)
    {
        var n = Raw(key);
        if (n is null) return null;
#pragma warning disable S1244 // exact integrality test: a value is whole iff it equals its floor
        return n is JsonValue v && v.TryGetValue<string>(out var s) ? s : throw Fail(key, "Expected a string.");
    }

    public bool Bool(string key, bool fallback)
    {
        var n = Raw(key);
        if (n is null) return fallback;
        return n is JsonValue v && v.TryGetValue<bool>(out var b) ? b : throw Fail(key, "Expected true or false.");
    }

    public int Int(string key, int fallback)
    {
        var n = Raw(key);
        if (n is null) return fallback;
        return n is JsonValue v && v.TryGetValue<double>(out var d) && d == Math.Floor(d) && Math.Abs(d) < int.MaxValue
            ? (int)d : throw Fail(key, "Expected an integer.");
#pragma warning restore S1244
    }

    public JsonNodeReader? OptObject(string key)
    {
        var n = Raw(key);
        return n is null ? null : Of(n, ChildPath(key));
    }

    /// <summary>Elements of an optional array (empty when absent). Each element comes with its path.</summary>
    public IEnumerable<(JsonNode? Node, string Path)> Array(string key)
    {
        var n = Raw(key);
        if (n is null) yield break;
        if (n is not JsonArray arr) throw Fail(key, "Expected an array.");
        for (var i = 0; i < arr.Count; i++) yield return (arr[i], IndexPath(ChildPath(key), i));
    }

    public IEnumerable<(string Key, JsonNode? Node, string Path)> Properties(string key)
    {
        var n = Raw(key);
        if (n is null) yield break;
        if (n is not JsonObject o) throw Fail(key, "Expected an object.");
        foreach (var kv in o) yield return (kv.Key, kv.Value, ChildPath(key) + "." + kv.Key);
    }

    public IEnumerable<KeyValuePair<string, JsonNode?>> Entries => _obj;

    public static string StringValue(JsonNode? n, string path) =>
        n is JsonValue v && v.TryGetValue<string>(out var s) ? s : throw new DialogFormatException(path, "Expected a string.");
}
