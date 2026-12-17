using System.Numerics;
using System.Text.Json;

namespace PG.Core.Terrains;

/// <summary>Что сплайн делает с землёй.</summary>
public enum SplineMode { Road, River, Mask }

/// <summary>
/// Сплайн земли: дорога выравнивает полосу по линии, река прорезает русло, маска красит область.
/// Точки — в метрах от середины земли (Y — от её высоты). Ни высоты, ни краска в файле не меняются: сплайны ложатся при каждой сборке.
/// </summary>
public sealed record LandSpline(SplineMode Mode, Vector3[] Points, bool Closed, float Width, float Falloff, float Depth, int Layer)
{
    public const int Steps = 16;            // столько же отрезков на участок, сколько рисует редактор (scene/rails.py)

    public static IReadOnlyList<LandSpline> Read(JsonElement list) =>
        list.ValueKind != JsonValueKind.Array ? [] : list.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object).Select(e =>
        {
            var c = new ComponentReader(e);
            var points = e.TryGetProperty("Points", out var p) && p.ValueKind == JsonValueKind.Array
                ? p.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.Array && v.GetArrayLength() == 3)
                    .Select(v => new Vector3(v[0].GetSingle(), v[1].GetSingle(), v[2].GetSingle())).ToArray() : [];
            var mode = Enum.TryParse<SplineMode>(c.Text("Mode", "Road"), out var m) ? m : SplineMode.Road;
            return new LandSpline(mode, points, c.Bool("Closed", mode == SplineMode.Mask), Math.Max(.1f, c.Float("Width", 6)), Math.Max(0, c.Float("Falloff", 4)),
                c.Float("Depth", 2), (int)Math.Clamp(c.Float("Layer", 0), 0, TerrainData.Layers));
        }).Where(s => s.Points.Length >= 2).ToList();

    /// <summary>Плавная линия через точки (Катмулл — Ром), та же, что у рельсов камеры.</summary>
    public Vector3[] Curve()
    {
        var p = Closed && Points.Length > 2 ? [.. Points, Points[0]] : Points;
        Vector3 At(int i) => Closed && Points.Length > 2 ? p[(i % (p.Length - 1) + p.Length - 1) % (p.Length - 1)] : p[Math.Clamp(i, 0, p.Length - 1)];
        var result = new List<Vector3>();
        for (int i = 0; i < p.Length - 1; i++)
        {
            Vector3 a = At(i - 1), b = p[i], c = p[i + 1], d = At(i + 2);
            for (int n = 0; n < Steps; n++)
            {
                float t = n / (float)Steps;
                result.Add((b * 2 + (c - a) * t + (a * 2 - b * 5 + c * 4 - d) * (t * t) + (b * 3 - a - c * 3 + d) * (t * t * t)) * .5f);
            }
        }
        result.Add(p[^1]);
        return [.. result];
    }

    /// <summary>Форма: дороги выравнивают, реки режут. Меняет heights на месте.</summary>
    public static void Shape(float[] heights, int side, float size, IReadOnlyList<LandSpline> splines)
    {
        foreach (var spline in splines) spline.Touch(heights, null, side, size);
    }

    /// <summary>Краска сплайнов по уже готовой форме. Меняет paint на месте.</summary>
    public static void Paint(byte[] paint, float[] heights, int side, float size, IReadOnlyList<LandSpline> splines)
    {
        foreach (var spline in splines.Where(s => s.Layer > 0)) spline.Touch(heights, paint, side, size);
    }

    /// <summary>paint == null — менять форму, иначе — только красить.</summary>
    private void Touch(float[] heights, byte[]? paint, int side, float size)
    {
        var line = Curve();
        float step = size / (side - 1), half = Width / 2, reach = half + Falloff;
        var (distance, height) = Nearest(line, side, size, reach);
        bool area = Mode == SplineMode.Mask && Closed;
        Parallel.For(0, side, z =>
        {
            for (int x = 0; x < side; x++)
            {
                int at = z * side + x;
                float d = distance[at];
                bool inside = area && Inside(line, new Vector2(x * step - size / 2, z * step - size / 2));
                if (!inside && d > reach) continue;
                float edge = inside ? 1 : d <= half ? 1 : Smooth(1 - (d - half) / Math.Max(Falloff, 1e-3f));
                if (paint is null)
                {
                    if (Mode == SplineMode.Road) heights[at] += (height[at] - heights[at]) * edge;
                    else if (Mode == SplineMode.River)
                    {
                        float across = Math.Min(d / half, 1), bed = height[at] - Depth * (1 - across * across);
                        if (bed < heights[at]) heights[at] += (bed - heights[at]) * edge;
                    }
                }
                else
                {
                    // краска — по самой полосе, с узким мягким краем: иначе вся насыпь стала бы дорогой
                    float k = inside ? 1 : area ? edge : Math.Clamp(1 - (d - half) / Math.Max(Math.Min(Falloff, 1), 1e-3f), 0, 1);
                    if (k > 0) Add(paint, at, Layer - 1, Smooth(k));
                }
            }
        });
    }

    /// <summary>Расстояние по земле до линии и высота линии в ближайшей её точке — для каждой точки сетки рядом.</summary>
    private static (float[] Distance, float[] Height) Nearest(Vector3[] line, int side, float size, float reach)
    {
        var distance = new float[side * side];
        var height = new float[side * side];
        Array.Fill(distance, float.MaxValue);
        float step = size / (side - 1);
        for (int i = 0; i < line.Length - 1; i++)
        {
            Vector3 a = line[i], b = line[i + 1];
            int x0 = Math.Max(0, (int)((MathF.Min(a.X, b.X) - reach + size / 2) / step)), x1 = Math.Min(side - 1, (int)MathF.Ceiling((MathF.Max(a.X, b.X) + reach + size / 2) / step));
            int z0 = Math.Max(0, (int)((MathF.Min(a.Z, b.Z) - reach + size / 2) / step)), z1 = Math.Min(side - 1, (int)MathF.Ceiling((MathF.Max(a.Z, b.Z) + reach + size / 2) / step));
            var ab = new Vector2(b.X - a.X, b.Z - a.Z);
            float length = ab.LengthSquared();
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    var q = new Vector2(x * step - size / 2 - a.X, z * step - size / 2 - a.Z);
                    float t = length > 0 ? Math.Clamp(Vector2.Dot(q, ab) / length, 0, 1) : 0;
                    float d = (q - ab * t).Length();
                    int at = z * side + x;
                    if (d < distance[at]) (distance[at], height[at]) = (d, a.Y + (b.Y - a.Y) * t);
                }
        }
        return (distance, height);
    }

    private static bool Inside(Vector3[] line, Vector2 p)
    {
        bool inside = false;
        for (int i = 0, j = line.Length - 1; i < line.Length; j = i++)
            if ((line[i].Z > p.Y) != (line[j].Z > p.Y) && p.X < (line[j].X - line[i].X) * (p.Y - line[i].Z) / (line[j].Z - line[i].Z) + line[i].X)
                inside = !inside;
        return inside;
    }

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }

    /// <summary>Добавить слою долю k: остальные уступают поровну своей доле, в сумме по-прежнему 255.</summary>
    private static void Add(byte[] paint, int at, int layer, float k)
    {
        int start = at * TerrainData.Layers, total = 0;
        Span<float> w = stackalloc float[TerrainData.Layers];
        for (int n = 0; n < w.Length; n++) w[n] = paint[start + n] * (1 - k);
        w[layer] += 255 * k;
        for (int n = 0; n < w.Length; n++) total += paint[start + n] = (byte)w[n];
        paint[start + layer] = (byte)(paint[start + layer] + 255 - total);
    }
}

/// <summary>Земля целиком, как её видит игра: лепка, правила раскраски и сплайны вместе. Сами поля Heights и Paint не меняются.</summary>
public static class LandShape
{
    public static (float[] Heights, byte[] Paint) Read(ComponentReader c)
    {
        int side = TerrainData.Side(c);
        float size = c.Float("Size", 100f);
        var heights = TerrainData.Heights(c.Text("Heights", ""), side);         // каждый раз новые массивы: менять можно
        var paint = TerrainData.Weights(c, side);              // по восемь долей на точку
        Apply(c, heights, paint, side, size);
        return (heights, paint);
    }

    /// <summary>
    /// Только форма: лепка и сплайны (дорога ровная), без краски. Физике краска не нужна, а её разбор и правила раскраски —
    /// лишняя работа (17.12). Тело земли при запуске Play её Main — ~1,2 с: высоты 0,35 с, остальное — высотное поле Box3D.
    /// </summary>
    public static float[] ReadHeights(ComponentReader c)
    {
        int side = TerrainData.Side(c);
        var heights = TerrainData.Heights(c.Text("Heights", ""), side);
        LandSpline.Shape(heights, side, c.Float("Size", 100f), LandSpline.Read(c.Json("Splines")));
        return heights;
    }

    /// <summary>Есть ли у земли сплайны или правила: без них форма — это просто лепка и краска.</summary>
    public static bool Plain(ComponentReader c) => LandSpline.Read(c.Json("Splines")).Count == 0 && PaintRule.Read(c.Json("Rules")).Count == 0;

    /// <summary>Наложить сплайны и правила на готовые массивы, на месте.</summary>
    public static void Apply(ComponentReader c, float[] heights, byte[] paint, int side, float size)
    {
        var splines = LandSpline.Read(c.Json("Splines"));
        LandSpline.Shape(heights, side, size, splines);
        var ruled = PaintRule.Apply(paint, heights, side, size, PaintRule.Read(c.Json("Rules")));
        if (!ReferenceEquals(ruled, paint)) ruled.CopyTo(paint, 0);
        LandSpline.Paint(paint, heights, side, size, splines);          // поверх правил: дорога на склоне остаётся дорогой, а не камнем
    }
}
