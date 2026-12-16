using System.Text.Json;
using System.Text.Json.Nodes;
using PG.Core.Terrains;

namespace PG.Editor.Core;

/// <summary>
/// Где земля и сплайны земли в документе (перенос с editor core/land/ground.py и land_splines.py). Сплайн — объект с
/// TerrainSpline, точки — его дети; в поле Splines у земли точки — в метрах от её середины. Форму дорог и рек считает тот же
/// код, что у движка (PG.Core LandSplines.Shape), — объекты в редакторе встают на дорогу и в русло. Где земли нет — плоскость y = 0.
/// </summary>
public static class LandGround
{
    public const string Component = "TerrainSpline";
    private const int RaySteps = 1500;

    private static bool Off(JsonObject e, string name) => e["off"] is JsonArray off && off.Any(o => Records.Text(o) == name);

    private static IEnumerable<KeyValuePair<string, JsonNode?>> ByOrder(JsonObject scene) => scene.OrderBy(e => Section.Number(e.Value!["order"]) ?? 0);

    /// <summary>Точки сплайна в мире, по порядку детей (папки не в счёт).</summary>
    public static List<(float X, float Y, float Z)> PointsOf(JsonObject scene, string spline) =>
        [.. ByOrder(scene).Where(e => Records.Text(e.Value!["parent"]) == spline && !(e.Value["folder"] is JsonValue f && (bool)f)).Select(e => Transforms.Origin(scene, e.Key))];

    /// <summary>Все включённые сплайны сцены: (значения компонента, точки в мире).</summary>
    public static List<(JsonObject Values, List<(float X, float Y, float Z)> Points)> Splines(JsonObject scene)
    {
        var found = new List<(JsonObject, List<(float, float, float)>)>();
        foreach (var (id, node) in ByOrder(scene))
        {
            var e = node!.Map();
            if (e["components"]?[Component] is not JsonObject values || !Transforms.Visible(scene, id) || Off(e, Component)) continue;
            var points = PointsOf(scene, id);
            if (points.Count >= 2) found.Add((values, points));
        }
        return found;
    }

    private static double R4(double v) => Math.Round(v, 4, MidpointRounding.ToEven);

    /// <summary>Поле Splines для этой земли: точки — в метрах от её середины.</summary>
    public static JsonArray ForTerrain(JsonObject scene, string terrain, List<(JsonObject Values, List<(float X, float Y, float Z)> Points)>? found = null)
    {
        var center = Transforms.Origin(scene, terrain);
        return [.. (found ?? Splines(scene)).Select(s => (JsonNode)Records.With(s.Values, ("Points",
            new JsonArray([.. s.Points.Select(p => (JsonNode)new JsonArray(R4((double)p.X - center.X), R4((double)p.Y - center.Y), R4((double)p.Z - center.Z)))]))))];
    }

    /// <summary>Запись для движка: у земли — со сплайнами, остальные как есть.</summary>
    public static JsonObject? WithSplines(JsonObject scene, string id, JsonObject? record, List<(JsonObject, List<(float, float, float)>)>? found = null)
    {
        if (record is null || record["components"]?["Terrain"] is not JsonObject land) return record;
        var lines = ForTerrain(scene, id, found);
        if (lines.Count == 0) return record;
        var components = Records.Merge(record["components"]!.Map());
        components["Terrain"] = Records.With(land, ("Splines", lines));
        return Records.With(record, ("components", components));
    }

    /// <summary>Задевает ли правка сплайны: сам сплайн, его точка или удалённый объект (мог быть сплайном).</summary>
    public static bool Touches(JsonObject scene, IEnumerable<string> ids) =>
        ids.Any(i => scene[i] is not JsonObject e || e["components"]!.AsObject().ContainsKey(Component)
            || Records.Text(e["parent"]) is { } p && scene[p]?["components"]?.AsObject().ContainsKey(Component) == true);

    // --- высота земли ---------------------------------------------------------------------------------
    /// <summary>Земля в мире: середина, размер, клеток и высоты с дорогами и реками.</summary>
    public sealed record Land(double X, double Y, double Z, double Size, int Cells, float[] Ground);

    public static List<Land> Terrains(JsonObject scene)
    {
        var found = Splines(scene);
        var lands = new List<Land>();
        foreach (var (id, node) in scene)
        {
            if (node!["components"]?["Terrain"] is not JsonObject values || !Transforms.Visible(scene, id)) continue;
            int side = int.TryParse(Records.Text(values["Resolution"]), out var s) && PG.Core.TerrainData.Sides.Contains(s) ? s : PG.Core.TerrainData.Resolution;
            var heights = PG.Core.TerrainData.Heights(Records.Text(values["Heights"]) ?? "", side);
            float size = (float)Section.Number(values["Size"])!.Value;
            if (found.Count > 0)
            {
                heights = (float[])heights.Clone();
                var lines = ForTerrain(scene, id, found);
                LandSpline.Shape(heights, side, size, LandSpline.Read(JsonSerializer.SerializeToElement(lines)));
            }
            var c = Transforms.Origin(scene, id);
            lands.Add(new Land(c.X, c.Y, c.Z, size, side - 1, heights));
        }
        return lands;
    }

    /// <summary>Высота одной земли в точке мира; NaN за краем (билинейно, как Terrain.sample).</summary>
    public static double Sample(Land t, double x, double z)
    {
        double u = (x - t.X) / t.Size + .5, v = (z - t.Z) / t.Size + .5;
        if (u < 0 || u > 1 || v < 0 || v > 1) return double.NaN;
        double gx = u * t.Cells, gz = v * t.Cells;
        int ix = Math.Min((int)gx, t.Cells - 1), iz = Math.Min((int)gz, t.Cells - 1), side = t.Cells + 1;
        double fx = gx - ix, fz = gz - iz;
        double H(int row, int col) => t.Ground[row * side + col];
        double top = H(iz, ix) * (1 - fx) + H(iz, ix + 1) * fx, low = H(iz + 1, ix) * (1 - fx) + H(iz + 1, ix + 1) * fx;
        return top * (1 - fz) + low * fz + t.Y;
    }

    /// <summary>Высота земли в точке: самая высокая из земель над ней, иначе 0.</summary>
    public static double Height(IReadOnlyList<Land> lands, double x, double z)
    {
        double best = double.NaN;
        foreach (var t in lands)
        {
            var h = Sample(t, x, z);
            if (!double.IsNaN(h) && (double.IsNaN(best) || h > best)) best = h;
        }
        return double.IsNaN(best) ? 0 : best;
    }

    public static double HeightAt(JsonObject scene, double x, double z) => Height(Terrains(scene), x, z);

    /// <summary>Точка земли на луче или null: шаги по нарастающей (как np.geomspace от 0,1 до limit), между последними — уточнить.</summary>
    public static (double X, double Y, double Z)? Raycast(JsonObject scene, (double X, double Y, double Z) start, (double X, double Y, double Z) direction, double limit)
    {
        var lands = Terrains(scene);
        double length = Math.Sqrt(direction.X * direction.X + direction.Y * direction.Y + direction.Z * direction.Z);
        var d = (direction.X / length, direction.Y / length, direction.Z / length);
        if (lands.Count == 0)
        {
            double k = Math.Abs(d.Item2) > 1e-6 ? -start.Y / d.Item2 : -1;
            return k > 0 && k < limit ? (start.X + d.Item1 * k, start.Y + d.Item2 * k, start.Z + d.Item3 * k) : null;
        }
        double low = Math.Log10(.1), high = Math.Log10(limit), step = (high - low) / (RaySteps - 1);
        double At(int i) => i == 0 ? .1 : i == RaySteps - 1 ? limit : Math.Pow(10, low + i * step);
        double Gap(double t) => start.Y + d.Item2 * t - Height(lands, start.X + d.Item1 * t, start.Z + d.Item3 * t);
        double previous = 0;
        for (int n = 0; n < RaySteps; n++)
        {
            double t = At(n), gap = Gap(t);
            if (gap <= 0)
            {
                if (n == 0) return start;
                double k = previous / (previous - gap), hit = At(n - 1) + (t - At(n - 1)) * k;
                var (x, z) = (start.X + d.Item1 * hit, start.Z + d.Item3 * hit);
                return (x, Height(lands, x, z), z);
            }
            previous = gap;
        }
        return null;
    }

    // --- строки поля Terrain ----------------------------------------------------------------------------
    /// <summary>Строка для поля Heights (полосами, как пишет кисть движка).</summary>
    public static string EncodedHeights(float[] heights, int side) =>
        TerrainBrush.Encode(System.Runtime.InteropServices.MemoryMarshal.AsBytes(heights.AsSpan()), side, 4);

    /// <summary>Значения Terrain с новой краской (side × side × 8). Paint2 пишется, только если слои 5–8 где-то есть.</summary>
    public static JsonObject Painted(JsonObject values, byte[] weights, int side)
    {
        var (low, high) = PG.Core.TerrainData.Split(weights);
        var result = Records.With(values, ("Paint", TerrainBrush.Encode(low, side, 4, Records.Text(values["Paint"]) ?? "")));
        if (high.Any(b => b != 0) || !string.IsNullOrEmpty(Records.Text(values["Paint2"])))
            result["Paint2"] = TerrainBrush.Encode(high, side, 4, Records.Text(values["Paint2"]) ?? "");
        return result;
    }
}
