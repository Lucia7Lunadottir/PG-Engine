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

    /// <summary>
    /// Порядок путей как у sorted() над Path у Python: по частям пути, а не строкой. Папка «Little» раньше файла
    /// «Little Shiver.anim» (у строки пробел меньше «/», и порядок вышел бы другой).
    /// </summary>
    public static readonly IComparer<string> PathOrder = Comparer<string>.Create((a, b) =>
    {
        var (x, y) = (a.Replace('\\', '/').Split('/'), b.Replace('\\', '/').Split('/'));
        for (int i = 0; i < Math.Min(x.Length, y.Length); i++)
            if (string.CompareOrdinal(x[i], y[i]) is int c && c != 0) return c;
        return x.Length.CompareTo(y.Length);
    });
}
