using System.Text.Json;

namespace PG.Core;

/// <summary>Объект сцены в том виде, в каком он лежит в файле .pgscene.</summary>
public sealed record EntityRecord(
    string? Parent,
    bool Active,
    IReadOnlyDictionary<string, JsonElement> Components)
{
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
        return new EntityRecord(parent, active, components);
    }
}
