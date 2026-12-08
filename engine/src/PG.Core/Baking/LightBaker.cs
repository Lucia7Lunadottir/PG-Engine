using System.Numerics;

namespace PG.Core.Baking;

/// <summary>Лампа для запекания. Range меньше или равен нулю — солнце, Way — куда светит. Cos — косинусы внешнего и внутреннего края прожектора; −1 — светит во все стороны.</summary>
public readonly record struct BakeLamp(Vector3 Place, Vector3 Way, Vector3 Color, float Range, float CosOuter, float CosInner)
{
    private const float Dimmest = .005f;

    /// <summary>Светящийся предмет, который может двигаться: в кубики его не положить, поэтому он — светящийся шар. Только для живого света.</summary>
    public static BakeLamp Ball(Vector3 place, Vector3 glow, float radius) =>
        new(place, Vector3.Zero, glow, Math.Clamp(radius * MathF.Sqrt(Math.Max(glow.X, Math.Max(glow.Y, glow.Z)) / Dimmest), radius * 2, 100), -2, radius);
}

/// <summary>Сцена для запекания: по три точки, одному цвету и одному свечению на треугольник. Glows пусто — ничего не светится.</summary>
public sealed record BakeScene(Vector3[] Points, Vector3[] Colors, IReadOnlyList<BakeLamp> Lamps, Func<Vector3, Vector3> Sky, Vector3[]? Glows = null);

/// <summary>Сетка световых точек: первая, сколько по осям, шаг в метрах.</summary>
public readonly record struct ProbeGrid(Vector3 Start, int X, int Y, int Z, float Step)
{
    public int Count => X * Y * Z;

    public Vector3 Place(int i) => Start + new Vector3(i % X, i / X % Y, i / X / Y) * Step;
}

/// <summary>Отражённый свет и небо в одной точке: на канал — сколько светит с каждой стороны (xyz) и в среднем (w).</summary>
public record struct Probe(Vector4 R, Vector4 G, Vector4 B)
{
    /// <summary>Сколько света получит поверхность, которая смотрит туда.</summary>
    public readonly Vector3 Light(Vector3 normal)
    {
        var n = new Vector4(normal, 1);
        return Vector3.Max(Vector3.Zero, new Vector3(Vector4.Dot(R, n), Vector4.Dot(G, n), Vector4.Dot(B, n)));
    }
}

/// <summary>Пускает лучи из каждой точки сетки и считает, сколько света туда приходит. На всех ядрах.</summary>
public sealed class LightBaker(BakeScene scene)
{
    private const float Infinity = 1e5f, Skin = 1e-3f;
    private const int MostBounces = 8;

    private readonly RayTree tree = new(scene.Points);

    /// <summary>rays — лучей из точки, bounces — сколько раз свет отскакивает. progress — готовая доля; из любого потока.</summary>
    public Probe[] Bake(ProbeGrid grid, int rays, int bounces, Action<float>? progress = null, CancellationToken stop = default)
    {
        var result = new Probe[grid.Count];
        var inside = new bool[grid.Count];
        int done = 0;
        Parallel.For(0, grid.Count, new ParallelOptions { CancellationToken = stop }, i =>
        {
            (result[i], inside[i]) = Gather(grid.Place(i), rays, Math.Clamp(bounces, 1, MostBounces), new Random(i * 7919 + 17));
            int now = Interlocked.Increment(ref done);
            if (now % 64 == 0) progress?.Invoke((float)now / grid.Count);
        });
        Mend(grid, result, inside);
        return result;
    }

    private (Probe, bool Inside) Gather(Vector3 from, int rays, int bounces, Random random)
    {
        Vector4 r = default, g = default, b = default;
        int backs = 0;
        for (int i = 0; i < rays; i++)
        {
            var way = Sphere(random);
            var light = Trace(from, way, bounces, random, out bool back);
            if (back) backs++;
            // полярные доли L1: средний свет и наклон, уже свёрнутые с косинусом поверхности
            var weight = new Vector4(way * 2, 1) / rays;
            r += weight * light.X;
            g += weight * light.Y;
            b += weight * light.Z;
        }
        return (new Probe(r, g, b), backs > rays / 4);
    }

    /// <summary>Сколько света приходит оттуда. back — попали в изнанку: точка внутри стены.</summary>
    private Vector3 Trace(Vector3 from, Vector3 way, int bounces, Random random, out bool back)
    {
        Vector3 sum = Vector3.Zero, part = Vector3.One;
        back = false;
        for (int n = 0; n <= bounces; n++)
        {
            var hit = tree.Cast(from, way, Infinity);
            if (hit.Triangle < 0) return sum + part * scene.Sky(way);
            int at = hit.Triangle * 3;
            var normal = Vector3.Normalize(Vector3.Cross(scene.Points[at + 1] - scene.Points[at], scene.Points[at + 2] - scene.Points[at]));
            if (Vector3.Dot(normal, way) > 0)
            {
                if (n == 0)
                {
                    back = true;
                    return Vector3.Zero;
                }
                normal = -normal;
            }
            if (scene.Glows is { } glows) sum += part * glows[hit.Triangle];
            if (n == bounces) break;
            part *= scene.Colors[hit.Triangle];
            from = from + way * hit.Distance + normal * Skin;
            sum += part * Direct(from, normal);
            way = Sphere(random) + normal;
            way = way.LengthSquared() > 1e-8f ? Vector3.Normalize(way) : normal;       // чаще туда, откуда света больше
        }
        return sum;
    }

    private Vector3 Direct(Vector3 at, Vector3 normal)
    {
        var sum = Vector3.Zero;
        foreach (var lamp in scene.Lamps)
        {
            Vector3 way = -lamp.Way;
            float far = Infinity, power = 1;
            if (lamp.Range > 0)
            {
                way = lamp.Place - at;
                far = way.Length();
                if (far >= lamp.Range || far < 1e-4f) continue;
                way /= far;
                power = Fading(far, lamp.Range);
                if (lamp.CosOuter > -1)
                {
                    float edge = Math.Clamp((Vector3.Dot(-way, lamp.Way) - lamp.CosOuter) / Math.Max(1e-4f, lamp.CosInner - lamp.CosOuter), 0, 1);
                    power *= edge * edge;
                }
            }
            float facing = Vector3.Dot(way, normal);
            if (facing <= 0 || power <= 0 || tree.Blocked(at, way, far - Skin)) continue;
            sum += lamp.Color * (power * facing);
        }
        return sum;
    }

    /// <summary>Как слабеет лампа: то же самое, что в шейдере LightUtil.</summary>
    public static float Fading(float far, float range)
    {
        float near = range * .1f, edge = Math.Clamp(1 - MathF.Pow(far / range, 4), 0, 1);
        return edge * edge / MathF.Max(far * far, near * near);
    }

    /// <summary>Точки внутри стен берут свет у соседей: иначе у стен были бы чёрные пятна.</summary>
    private static void Mend(ProbeGrid grid, Probe[] all, bool[] bad)
    {
        for (int round = 0; round < 8 && bad.Any(b => b); round++)
        {
            var (next, still) = ((Probe[])all.Clone(), (bool[])bad.Clone());
            for (int i = 0; i < all.Length; i++)
            {
                if (!bad[i]) continue;
                int x = i % grid.X, y = i / grid.X % grid.Y, z = i / grid.X / grid.Y, count = 0;
                Vector4 r = default, g = default, b = default;
                foreach (var (dx, dy, dz) in ((int, int, int)[])[(1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)])
                {
                    int a = x + dx, c = y + dy, d = z + dz;
                    if (a < 0 || c < 0 || d < 0 || a >= grid.X || c >= grid.Y || d >= grid.Z) continue;
                    int other = a + grid.X * (c + grid.Y * d);
                    if (bad[other]) continue;
                    (r, g, b, count) = (r + all[other].R, g + all[other].G, b + all[other].B, count + 1);
                }
                if (count == 0) continue;
                next[i] = new Probe(r / count, g / count, b / count);
                still[i] = false;
            }
            next.CopyTo(all, 0);
            still.CopyTo(bad, 0);
        }
    }

    private static Vector3 Sphere(Random random)
    {
        float y = random.NextSingle() * 2 - 1, turn = random.NextSingle() * MathF.Tau, side = MathF.Sqrt(Math.Max(0, 1 - y * y));
        return new Vector3(MathF.Cos(turn) * side, y, MathF.Sin(turn) * side);
    }
}
