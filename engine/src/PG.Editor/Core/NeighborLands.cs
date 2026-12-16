using System.Text.Json.Nodes;
using PG.Core.Terrains;

namespace PG.Editor.Core;

/// <summary>
/// Соседние ландшафты: поставить рядом новый (перенос с editor core/land/neighbors.py). Края нового плавно продолжают
/// соседей; после мазка края сшивает движок (PG.Core/Terrains/LandWeld.cs).
/// </summary>
public static class NeighborLands
{
    private const double Close = .01;        // какую часть размера соседи могут не совпадать
    private const double Blend = .3;         // на какой части нового ландшафта края переходят в ровное поле
    private static readonly (int X, int Z)[] Edges = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    /// <summary>Земля в мире: середина, размер, клеток, высоты (side × side, по рядам).</summary>
    public sealed record Land(double X, double Y, double Z, double Size, int Cells, float[] Heights);

    private static int SideOf(JsonObject values) => int.TryParse(Records.Text(values["Resolution"]), out var s) && TerrainData.Sides.Contains(s) ? s : TerrainData.Resolution;

    private static Land LandOf(JsonObject values, (float X, float Y, float Z) center)
    {
        int side = SideOf(values);
        return new Land(center.X, center.Y, center.Z, Section.Number(values["Size"])!.Value, side - 1, TerrainData.Heights(Records.Text(values["Heights"]) ?? "", side));
    }

    private static Dictionary<string, Land> Lands(JsonObject scene) =>
        scene.Where(e => e.Value!["components"]!["Terrain"] is JsonObject && Transforms.Visible(scene, e.Key))
            .ToDictionary(e => e.Key, e => LandOf(e.Value!["components"]!["Terrain"]!.Map(), Transforms.Origin(scene, e.Key)));

    /// <summary>С какой стороны от a стоит b; null — не соседи.</summary>
    public static (int X, int Z)? SideOf(Land a, Land b)
    {
        if (Math.Abs(a.Size - b.Size) > Close * a.Size || a.Cells != b.Cells || Math.Abs(a.Y - b.Y) > 1e-3) return null;
        double x = (b.X - a.X) / a.Size, z = (b.Z - a.Z) / a.Size;
        var side = ((int)Math.Round(x, MidpointRounding.ToEven), (int)Math.Round(z, MidpointRounding.ToEven));
        return Edges.Contains(side) && Math.Abs(x - side.Item1) < Close && Math.Abs(z - side.Item2) < Close ? side : null;
    }

    /// <summary>(образец, середина нового ландшафта) в этой точке; null — занято или рядом нет ни одного.</summary>
    public static (string Sample, double X, double Y, double Z)? FreePlace(JsonObject scene, double px, double pz)
    {
        var lands = Lands(scene);
        if (lands.Values.Any(t => Math.Abs(px - t.X) < t.Size / 2 && Math.Abs(pz - t.Z) < t.Size / 2)) return null;
        foreach (var (id, t) in lands)
        {
            var side = ((int)Math.Round((px - t.X) / t.Size, MidpointRounding.ToEven), (int)Math.Round((pz - t.Z) / t.Size, MidpointRounding.ToEven));
            if (Edges.Contains(side)) return (id, t.X + side.Item1 * t.Size, t.Y, t.Z + side.Item2 * t.Size);
        }
        return null;
    }

    /// <summary>Новый объект: те же слои, края — от соседей (плавно уходят в ровное поле на Blend его ширины).</summary>
    public static JsonObject Made(JsonObject scene, string sample, (double X, double Y, double Z) place)
    {
        var old = scene[sample]!.Map();
        var values = Records.With(old["components"]!["Terrain"]!.Map(), ("Heights", ""), ("Paint", ""), ("Paint2", ""));
        int side = SideOf(values);
        var fresh = new Land(place.X, place.Y, place.Z, Section.Number(values["Size"])!.Value, side - 1, []);
        var heights = new double[side * side];
        var weight = new double[side * side];
        double step = 1.0 / (side - 1);                       // как np.linspace(0, 1, side): i * шаг
        var ramp = Enumerable.Range(0, side).Select(i => { double r = Math.Min(Math.Max(1 - i * step / Blend, 0), 1); return r * r; }).ToArray();
        foreach (var t in Lands(scene).Values)
        {
            if (SideOf(fresh, t) is not { } where) continue;
            // край соседа, что смотрит на новый: его первый или последний столбец (по x) или ряд (по z)
            double Edge(int i) => where switch
            {
                (1, 0) => t.Heights[i * side], (-1, 0) => t.Heights[i * side + side - 1],
                (0, 1) => t.Heights[i], _ => t.Heights[(side - 1) * side + i],
            };
            bool near = where is (-1, 0) or (0, -1);
            for (int row = 0; row < side; row++)
                for (int col = 0; col < side; col++)
                {
                    int along = where.X != 0 ? col : row;
                    double part = ramp[near ? along : side - 1 - along];
                    heights[row * side + col] += part * Edge(where.X != 0 ? row : col);
                    weight[row * side + col] += part;
                }
        }
        var floats = new float[side * side];
        for (int i = 0; i < floats.Length; i++) floats[i] = (float)(heights[i] / Math.Max(weight[i], 1));
        values["Heights"] = TerrainBrush.Encode(System.Runtime.InteropServices.MemoryMarshal.AsBytes(floats.AsSpan()), side, sizeof(float));
        var components = Records.Merge(old["components"]!.Map());
        components["Transform"] = Records.With(components["Transform"] as JsonObject ?? [], ("Position", new JsonArray(place.X, place.Y, place.Z)));
        components["Terrain"] = values;
        return Records.With(old, ("components", components));
    }
}
