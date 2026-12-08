using System.Text.Json;

namespace PG.Core;

/// <summary>Объект сцены в том виде, в каком он лежит в файле .pgscene.</summary>
public sealed record EntityRecord(
    string Name,
    string? Parent,
    bool Active,
    IReadOnlyDictionary<string, JsonElement> Components)
{
    private KeyValuePair<string, JsonElement>[]? pairs;

    /// <summary>Компоненты списком: обходить его можно без мусора.</summary>
    public KeyValuePair<string, JsonElement>[] Pairs => pairs ??= [.. Components];

    /// <summary>Место среди братьев в дереве объектов.</summary>
    public double Order { get; init; }

    public string Layer { get; init; } = "Default";

    public IReadOnlyList<string> Tags { get; init; } = [];

    public static EntityRecord Parse(JsonElement json)
    {
        var components = new Dictionary<string, JsonElement>();
        if (json.TryGetProperty("components", out var all) && all.ValueKind == JsonValueKind.Object)
            foreach (var pair in all.EnumerateObject())
                components[pair.Name] = pair.Value.Clone();
        // выключенного компонента для движка просто нет
        if (json.TryGetProperty("off", out var off) && off.ValueKind == JsonValueKind.Array)
            foreach (var name in off.EnumerateArray())
                if (name.ValueKind == JsonValueKind.String) components.Remove(name.GetString()!);

        string? parent = json.TryGetProperty("parent", out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
        bool active = !json.TryGetProperty("active", out var a) || a.ValueKind != JsonValueKind.False;
        string title = json.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString()! : "";
        return new EntityRecord(title, parent, active, components) {
            Order = json.TryGetProperty("order", out var o) && o.ValueKind == JsonValueKind.Number ? o.GetDouble() : 0,
            Layer = json.TryGetProperty("layer", out var l) && l.ValueKind == JsonValueKind.String ? l.GetString()! : "Default",
            Tags = json.TryGetProperty("tags", out var t) && t.ValueKind == JsonValueKind.Array
                ? t.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToArray() : [],
        };
    }
}
