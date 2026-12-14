using System.Numerics;

namespace PG.Core.Baking;

/// <summary>Лампа для запекания. Range меньше или равен нулю — солнце, Way — куда светит. Cos — косинусы внешнего и внутреннего края прожектора; −1 — светит во все стороны.</summary>
public readonly record struct BakeLamp(Vector3 Place, Vector3 Way, Vector3 Color, float Range, float CosOuter, float CosInner);

/// <summary>Сцена для запекания: по три точки, одному цвету и одному свечению на треугольник. Glows пусто — ничего не светится.</summary>
public sealed record BakeScene(Vector3[] Points, Vector3[] Colors, IReadOnlyList<BakeLamp> Lamps, Func<Vector3, Vector3> Sky, Vector3[]? Glows = null)
{
    /// <summary>
    /// Дерево лучей по треугольникам сцены. Строится один раз, при первом обращении: камера едет, таблица кластеров живого света
    /// строится заново, а геометрия та же (её профайлер 16.12: дерево на 526 тысяч треугольников строилось при каждой
    /// пересборке — почти секунда на всех ядрах). Из любого потока.
    /// </summary>
    public RayTree Tree => SceneTrees.Of(Points);
}

/// <summary>
/// Деревья лучей по наборам точек. Дерево живёт, пока жив массив точек: копия сцены с теми же точками (`with { Lamps = … }`)
/// получает то же дерево, с другими — своё. Сцену забыли — сборщик мусора уберёт и дерево.
/// </summary>
internal static class SceneTrees
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Vector3[], RayTree> Known = [];

    public static RayTree Of(Vector3[] points)
    {
        lock (Known)                    // двое спросили разом — строит один, второй ждёт готовое
        {
            if (Known.TryGetValue(points, out var tree)) return tree;
            tree = new RayTree(points);
            Known.Add(points, tree);
            return tree;
        }
    }
}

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

    /// <summary>Шумоподавитель: сколько проходов (0 — выключен) и вес самой точки (<see cref="ProbeDenoise.SelfWeight"/>).</summary>
    public (int Passes, float Self) Denoise { get; init; } = (2, 2);

    private readonly RayTree tree = scene.Tree;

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
        var room = new (Vector3, Vector3)[grid.Count];
        Parallel.For(0, grid.Count, i => room[i] = ProbeDenoise.Room(tree, grid.Place(i)));
        return ProbeDenoise.Smooth(grid, result, inside, room, Denoise.Passes, Denoise.Self);        // шумоподавитель: соседи, которых видно, — без протекания сквозь стены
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

    private Vector3 Direct(Vector3 at, Vector3 normal) => LampShine.Direct(tree, scene.Lamps, at, normal);

    /// <summary>Как слабеет лампа: то же самое, что в шейдере PgLive. Вплотную свет не растёт без конца, но предел — не дальше полуметра.</summary>
    public static float Fading(float far, float range)
    {
        float near = MathF.Min(range * .1f, .5f), edge = Math.Clamp(1 - MathF.Pow(far / range, 4), 0, 1);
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
