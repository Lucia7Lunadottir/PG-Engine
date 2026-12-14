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
    private IReadOnlyDictionary<string, JsonElement>? pairsOf;

    /// <summary>
    /// Компоненты списком: обходить его можно без мусора. Список помнит, из какого словаря он сделан: копия записи
    /// с другими компонентами (<c>record with { Components = … }</c>) копирует и его — без этой проверки она видела бы старые.
    /// </summary>
    public KeyValuePair<string, JsonElement>[] Pairs
    {
        get
        {
            if (pairs is null || !ReferenceEquals(pairsOf, Components))
                (pairs, pairsOf) = ([.. Components], Components);
            return pairs;
        }
    }

    /// <summary>Место среди братьев в дереве объектов.</summary>
    public double Order { get; init; }

    public string Layer { get; init; } = "Default";

    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>Выключенные компоненты (галочка карточки) с их значениями: движок их не создаёт, клип может включить.</summary>
    public IReadOnlyDictionary<string, JsonElement> Off { get; init; } = new Dictionary<string, JsonElement>();

    public static EntityRecord Parse(JsonElement json)
    {
        var components = new Dictionary<string, JsonElement>();
        if (json.TryGetProperty("components", out var all) && all.ValueKind == JsonValueKind.Object)
            foreach (var pair in all.EnumerateObject())
                components[pair.Name] = pair.Value.Clone();
        // выключенного компонента для движка просто нет; его значения — в Off: клип может включить его в игре
        var switchedOff = new Dictionary<string, JsonElement>();
        if (json.TryGetProperty("off", out var off) && off.ValueKind == JsonValueKind.Array)
            foreach (var name in off.EnumerateArray())
                if (name.ValueKind == JsonValueKind.String && components.Remove(name.GetString()!, out var kept))
                    switchedOff[name.GetString()!] = kept;

        string? parent = json.TryGetProperty("parent", out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
        bool active = !json.TryGetProperty("active", out var a) || a.ValueKind != JsonValueKind.False;
        string title = json.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString()! : "";
        return new EntityRecord(title, parent, active, components) {
            Off = switchedOff,
            Order = json.TryGetProperty("order", out var o) && o.ValueKind == JsonValueKind.Number ? o.GetDouble() : 0,
            Layer = json.TryGetProperty("layer", out var l) && l.ValueKind == JsonValueKind.String ? l.GetString()! : "Default",
            Tags = json.TryGetProperty("tags", out var t) && t.ValueKind == JsonValueKind.Array
                ? t.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToArray() : [],
        };
    }
}
