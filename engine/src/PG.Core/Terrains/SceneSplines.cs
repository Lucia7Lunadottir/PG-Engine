using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PG.Core.Terrains;

/// <summary>
/// Сплайны земли (TerrainSpline: дороги, реки, маски) — в поле Splines у земли, когда сцена читается из файла.
/// Так же делает редактор (editor/pg_editor/core/land/land_splines.py), но только для сцены, которую сам отправляет
/// в движок. Сцены, загруженные по LoadScene (в «Играть» и в собранной игре), читались из файла без сплайнов: маска
/// травы не работала, трава росла везде (её 12.12). Точки — дети объекта со сплайном, в метрах от середины земли.
/// </summary>
public static class SceneSplines
{
    private const string Spline = "TerrainSpline", Terrain = "Terrain";

    public static Dictionary<string, EntityRecord> Mixed(Dictionary<string, EntityRecord> scene)
    {
        var lines = Lines(scene);
        if (lines.Count == 0) return scene;
        var result = new Dictionary<string, EntityRecord>(scene);
        foreach (var (id, record) in scene)
            if (record.Components.TryGetValue(Terrain, out var land) && land.ValueKind == JsonValueKind.Object && !land.TryGetProperty("Splines", out _))
                result[id] = record with { Components = new Dictionary<string, JsonElement>(record.Components) { [Terrain] = With(land, lines, Origin(scene, id)) } };
        return result;
    }

    /// <summary>Включённые сплайны: значения компонента и точки в мире, по порядку объектов.</summary>
    private static List<(JsonElement Values, List<Vector3> Points)> Lines(Dictionary<string, EntityRecord> scene)
    {
        var found = new List<(JsonElement, List<Vector3>)>();
        foreach (var (id, record) in scene.OrderBy(p => p.Value.Order))
        {
            if (!record.Components.TryGetValue(Spline, out var values) || !Visible(scene, id)) continue;
            var points = scene.Where(p => p.Value.Parent == id).OrderBy(p => p.Value.Order).Select(p => Origin(scene, p.Key)).ToList();
            if (points.Count >= 2) found.Add((values, points));
        }
        return found;
    }

    private static JsonElement With(JsonElement land, List<(JsonElement Values, List<Vector3> Points)> lines, Vector3 center)
    {
        var node = JsonNode.Parse(land.GetRawText())!.AsObject();
        var all = new JsonArray();
        foreach (var (values, points) in lines)
        {
            var one = JsonNode.Parse(values.GetRawText()) as JsonObject ?? [];
            one["Points"] = new JsonArray([.. points.Select(p => (JsonNode)new JsonArray(p.X - center.X, p.Y - center.Y, p.Z - center.Z))]);
            all.Add(one);
        }
        node["Splines"] = all;
        return JsonSerializer.SerializeToElement(node);
    }

    private static bool Visible(Dictionary<string, EntityRecord> scene, string? id)
    {
        for (int guard = 0; id is not null && scene.TryGetValue(id, out var record) && guard < 1000; guard++, id = record.Parent)
            if (!record.Active) return false;
        return true;
    }

    /// <summary>Место объекта в мире: его Transform внутри всех родителей.</summary>
    private static Vector3 Origin(Dictionary<string, EntityRecord> scene, string id)
    {
        var world = Matrix4x4.Identity;
        for (int guard = 0; scene.TryGetValue(id, out var record) && guard < 1000; guard++)
        {
            var t = record.Components.TryGetValue("Transform", out var json) ? Transform.Read(new ComponentReader(json)) : Transform.Identity;
            world *= Matrix4x4.CreateScale(t.Scale) * Matrix4x4.CreateFromQuaternion(t.Rotation) * Matrix4x4.CreateTranslation(t.Position);
            if (record.Parent is not { } parent) break;
            id = parent;
        }
        return world.Translation;
    }
}
