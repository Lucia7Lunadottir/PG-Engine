using System.Text.Json;
using System.Text.Json.Nodes;
using PG.Rendering;

namespace PG.EditorHost;

/// <summary>
/// Земля в правке из редактора приходит только изменившимися полосами строк: поле Terrain — {"$bands": полос,
/// "bands": {номер: полоса}} вместо целой строки (её 16.12: «завис при рисовании» — земля 1025 весила 5 МБ на каждую правку).
/// Здесь полосы подставляются в то, что уже есть у движка. Подставить некуда (движок перезапускался, землю создали заново) —
/// землю просим у редактора целиком (land_again), а эту правку для неё пропускаем. Сторона редактора — engine/scene_sync.py, LandBands.
/// </summary>
public static class LandBands
{
    private static readonly string[] Fields = ["Heights", "Paint", "Paint2"];

    /// <summary>Правка с целыми строками земли; ids — земли, которые надо прислать целиком.</summary>
    public static JsonElement Whole(JsonElement entities, SceneView view, List<string> ids)
    {
        JsonObject? rewritten = null;
        foreach (var entity in entities.EnumerateObject())
        {
            if (entity.Value.ValueKind != JsonValueKind.Object || !entity.Value.TryGetProperty("components", out var parts)
                || !parts.TryGetProperty("Terrain", out var land) || !Fields.Any(f => land.TryGetProperty(f, out var v) && v.ValueKind == JsonValueKind.Object))
                continue;
            rewritten ??= JsonNode.Parse(entities.GetRawText())!.AsObject();
            var terrain = rewritten[entity.Name]!["components"]!["Terrain"]!.AsObject();
            var known = view.Records.All.TryGetValue(entity.Name, out var record) && record.Components.TryGetValue("Terrain", out var have) ? have : default;
            foreach (var field in Fields)
            {
                if (terrain[field] is not JsonObject part) continue;
                var old = known.ValueKind == JsonValueKind.Object && known.TryGetProperty(field, out var o) ? o.GetString() ?? "" : "";
                if (Spliced(old, part) is { } whole) terrain[field] = whole;
                else
                {
                    rewritten.Remove(entity.Name);                  // подставить некуда: пусть пришлют целиком
                    ids.Add(entity.Name);
                    break;
                }
            }
        }
        if (rewritten is null) return entities;
        using var doc = JsonDocument.Parse(rewritten.ToJsonString());
        return doc.RootElement.Clone();
    }

    private static string? Spliced(string old, JsonObject part)
    {
        int count = (int)part["$bands"]!;
        if (!old.StartsWith("2:", StringComparison.Ordinal)) return null;
        var bands = old[2..].Split(',');
        if (bands.Length != count) return null;
        foreach (var (n, band) in part["bands"]!.AsObject()) bands[int.Parse(n, System.Globalization.CultureInfo.InvariantCulture)] = (string)band!;
        return "2:" + string.Join(",", bands);
    }
}
