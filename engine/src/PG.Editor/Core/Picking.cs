using System.Text.Json.Nodes;

namespace PG.Editor.Core;

/// <summary>
/// Во что попадает луч: щелчок по объекту и привязка к поверхности (перенос с editor core/picking.py и shapes.py).
/// Тело — коробка формы (шар — шаром); модели — коробка, которую сообщил движок (LearnModel). Земля — по её высотам.
/// </summary>
public sealed class Picking(SchemaRules rules)
{
    private const int LandSteps = 1500;
    private const double LandLimit = 5000;
    private static readonly (float, float, float) None = (1, 1, 1);
    private readonly Dictionary<string, ((float X, float Y, float Z) Middle, (float X, float Y, float Z) Size)> models = [];

    public sealed record Hit(string Id, (double X, double Y, double Z) Point, (double X, double Y, double Z) Normal, double Distance);

    public void LearnModel(string name, float[] low, float[] high) =>
        models[name] = (((low[0] + high[0]) / 2, (low[1] + high[1]) / 2, (low[2] + high[2]) / 2),
            (Math.Max(high[0] - low[0], 1e-3f), Math.Max(high[1] - low[1], 1e-3f), Math.Max(high[2] - low[2], 1e-3f)));

    /// <summary>(середина, размер) тела объекта; null — у него нет тела.</summary>
    public ((float X, float Y, float Z) Middle, (float X, float Y, float Z) Size)? Body(JsonObject entity)
    {
        if (entity["components"]?["MeshRenderer"] is not JsonObject mesh) return null;
        if (Records.Text(mesh["Model"]) is { Length: > 0 } model && models.TryGetValue(model, out var known)) return known;
        return ((0, 0, 0), rules.Meshes.GetValueOrDefault(Records.Text(mesh["Mesh"]) ?? "", None));
    }

    /// <summary>Углы коробки объекта в мире.</summary>
    public List<(float X, float Y, float Z)> Corners(JsonObject scene, string id)
    {
        var (m, s) = Body(scene[id]!.AsObject()) ?? ((0, 0, 0), None);
        var world = Transforms.World(scene, id);
        var result = new List<(float, float, float)>();
        foreach (var a in new[] { -s.X / 2, s.X / 2 })
            foreach (var b in new[] { -s.Y / 2, s.Y / 2 })
                foreach (var c in new[] { -s.Z / 2, s.Z / 2 })
                    result.Add(world.Map(m.X + a, m.Y + b, m.Z + c));
        return result;
    }

    private static (double T, double[] Normal)? Box(double[] o, double[] d, double[] size)
    {
        double near = double.NegativeInfinity, far = double.PositiveInfinity;
        double[]? normal = null;
        for (int i = 0; i < 3; i++)
        {
            double half = size[i] / 2;
            if (Math.Abs(d[i]) < 1e-9)
            {
                if (Math.Abs(o[i]) > half) return null;
                continue;
            }
            double a = (-half - o[i]) / d[i], b = (half - o[i]) / d[i];
            if (a > b) (a, b) = (b, a);
            if (a > near)
            {
                near = a;
                normal = new double[3];
                normal[i] = -Math.CopySign(1, d[i]);
            }
            far = Math.Min(far, b);
        }
        return normal is not null && near > 0 && near <= far ? (near, normal) : null;
    }

    private static (double T, double[] Normal)? Sphere(double[] o, double[] d, double[] size)
    {
        double r = size[0] / 2, a = Dot(d, d), b = Dot(o, d), inside = b * b - a * (Dot(o, o) - r * r);
        if (a < 1e-12 || inside < 0) return null;
        double t = (-b - Math.Sqrt(inside)) / a;
        return t > 0 ? (t, [o[0] + d[0] * t, o[1] + d[1] * t, o[2] + d[2] * t]) : null;
    }

    private static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];

    /// <summary>Ближайший объект на луче или null.</summary>
    public Hit? Cast(JsonObject scene, (double X, double Y, double Z) start, (double X, double Y, double Z) direction, ICollection<string>? skip = null)
    {
        Hit? best = null;
        foreach (var (id, node) in scene)
        {
            var entity = node!.AsObject();
            if (Body(entity) is not { } body || skip?.Contains(id) == true || !Transforms.Visible(scene, id)) continue;
            if (Transforms.World(scene, id).Inverted() is not { } inverse) continue;
            var mesh = entity["components"]!["MeshRenderer"]!;
            var o = inverse.Map((float)start.X, (float)start.Y, (float)start.Z);
            var v = inverse.MapVector((float)direction.X, (float)direction.Y, (float)direction.Z);
            double[] local = [o.X - body.Middle.X, o.Y - body.Middle.Y, o.Z - body.Middle.Z], d = [v.X, v.Y, v.Z], size = [body.Size.X, body.Size.Y, body.Size.Z];
            bool round = Records.Text(mesh["Model"]) is not { Length: > 0 } && Records.Text(mesh["Mesh"]) == "Sphere";
            var found = round ? Sphere(local, d, size) : Box(local, d, size);
            if (found is not { } f || best is not null && f.T >= best.Distance) continue;
            var n = f.Normal;                                  // нормаль в мир: обратная-транспонированная
            double nx = inverse[0, 0] * n[0] + inverse[1, 0] * n[1] + inverse[2, 0] * n[2];
            double ny = inverse[0, 1] * n[0] + inverse[1, 1] * n[1] + inverse[2, 1] * n[2];
            double nz = inverse[0, 2] * n[0] + inverse[1, 2] * n[1] + inverse[2, 2] * n[2];
            double length = Math.Sqrt(nx * nx + ny * ny + nz * nz);
            if (length > 0) (nx, ny, nz) = (nx / length, ny / length, nz / length);
            best = new Hit(id, (start.X + direction.X * f.T, start.Y + direction.Y * f.T, start.Z + direction.Z * f.T), (nx, ny, nz), f.T);
        }
        return best;
    }

    /// <summary>Ближайшая земля на луче или null: луч идёт по её высотам.</summary>
    public static Hit? Land(JsonObject scene, (double X, double Y, double Z) start, (double X, double Y, double Z) direction)
    {
        double length = Math.Sqrt(direction.X * direction.X + direction.Y * direction.Y + direction.Z * direction.Z);
        if (length < 1e-9) return null;
        var d = (X: direction.X / length, Y: direction.Y / length, Z: direction.Z / length);
        double low = Math.Log10(.1), step = (Math.Log10(LandLimit) - low) / (LandSteps - 1);
        double At(int i) => i == 0 ? .1 : i == LandSteps - 1 ? LandLimit : Math.Pow(10, low + i * step);
        var ids = scene.Where(e => e.Value!["components"]?["Terrain"] is JsonObject && Transforms.Visible(scene, e.Key)).Select(e => e.Key).ToList();
        var lands = LandGround.Terrains(scene);
        Hit? best = null;
        for (int k = 0; k < lands.Count && k < ids.Count; k++)
        {
            double previous = double.NaN;
            for (int n = 0; n < LandSteps; n++)
            {
                double t = At(n), gap = start.Y + d.Y * t - LandGround.Sample(lands[k], start.X + d.X * t, start.Z + d.Z * t);
                if (gap <= 0)
                {
                    double metres = n > 0 && previous > 0 ? At(n - 1) + (t - At(n - 1)) * previous / (previous - gap) : t;
                    double distance = metres / length;
                    if (best is null || distance < best.Distance)
                        best = new Hit(ids[k], (start.X + d.X * metres, start.Y + d.Y * metres, start.Z + d.Z * metres), (0, 1, 0), distance);
                    break;
                }
                previous = gap;
            }
        }
        return best;
    }

    /// <summary>Что под лучом ближе: тело объекта или земля.</summary>
    public Hit? Nearest(JsonObject scene, (double X, double Y, double Z) start, (double X, double Y, double Z) direction, ICollection<string>? skip = null)
    {
        var a = Cast(scene, start, direction, skip);
        var b = Land(scene, start, direction);
        return a is null ? b : b is null ? a : a.Distance <= b.Distance ? a : b;
    }
}
