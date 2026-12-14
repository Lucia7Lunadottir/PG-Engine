using System.Text.Json;
using System.Text.Json.Nodes;

namespace PG.Core;

/// <summary>Делает из префаба записи сцены с новыми id. Ссылки объектов префаба друг на друга ведут внутрь копии.</summary>
public static class PrefabCopy
{
    /// <summary>{id: запись}; корень получает rootId и встаёт в position. null, если префаб испорчен.</summary>
    public static JsonObject? Make(JsonElement prefab, string rootId, System.Numerics.Vector3 position)
    {
        if (prefab.ValueKind != JsonValueKind.Object || !prefab.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Object)
            return null;
        var root = new ComponentReader(prefab).Text("root", "");
        if (!items.TryGetProperty(root, out var first) || first.ValueKind != JsonValueKind.Object)
            return null;
        var ids = items.EnumerateObject().Select((p, n) => (p.Name, n)).ToDictionary(p => p.Name, p => p.Name == root ? rootId : $"{rootId}.{p.n}");
        var result = new JsonObject();
        foreach (var item in items.EnumerateObject())
        {
            if (JsonNode.Parse(item.Value.GetRawText()) is not JsonObject record) continue;
            record["parent"] = record["parent"] is JsonValue p && p.TryGetValue<string>(out var parent) && ids.TryGetValue(parent, out var own) ? own : null;
            if (record["components"] is JsonObject components)
            {
                Rename(components, ids);
                if (item.Name == root)
                {
                    if (components["Transform"] is not JsonObject) components["Transform"] = new JsonObject();
                    components["Transform"]!["Position"] = new JsonArray(position.X, position.Y, position.Z);
                }
            }
            result[ids[item.Name]] = record;
        }
        return result;
    }

    private static void Rename(JsonNode node, Dictionary<string, string> ids)
    {
        switch (node)
        {
            case JsonObject all:
                foreach (var (key, value) in all.ToList())
                    if (Renamed(value, ids) is { } id) all[key] = id;
                    else if (value is not null) Rename(value, ids);
                break;
            case JsonArray list:
                for (int i = 0; i < list.Count; i++)
                    if (Renamed(list[i], ids) is { } id) list[i] = id;
                    else if (list[i] is { } inner) Rename(inner, ids);
                break;
        }
    }

    private static string? Renamed(JsonNode? value, Dictionary<string, string> ids) =>
        value is JsonValue v && v.TryGetValue<string>(out var text) && ids.TryGetValue(text, out var id) ? id : null;
}
