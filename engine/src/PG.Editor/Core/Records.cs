using System.Text.Json.Nodes;

namespace PG.Editor.Core;

/// <summary>Записи как словари Python: {**a, **b} — ключи a, потом новые ключи b; совпавший ключ остаётся на своём месте.</summary>
public static class Records
{
    public static JsonObject Merge(params JsonObject?[] parts)
    {
        var result = new JsonObject();
        foreach (var part in parts)
            if (part is not null)
                foreach (var (k, v) in part) result[k] = v?.DeepClone();
        return result;
    }

    /// <summary>{**a, key: value, …}.</summary>
    public static JsonObject With(JsonObject a, params (string Key, JsonNode? Value)[] values)
    {
        var result = Merge(a);
        foreach (var (k, v) in values) result[k] = v?.DeepClone();
        return result;
    }

    public static string? Text(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    public static JsonObject Map(this JsonNode? n) => n as JsonObject ?? throw new FormatException("not an object");
}
