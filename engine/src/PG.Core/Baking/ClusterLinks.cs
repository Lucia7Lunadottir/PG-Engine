using System.Numerics;

namespace PG.Core.Baking;

/// <summary>
/// Таблица «кто кого видит»: для каждого кластера (или точки сетки) — какие кластеры и с каким весом. Строится один раз, в стороне,
/// лучами по дереву треугольников; в кадре свет — просто сумма по ней (так устроен Enlighten). Лучи — равномерной спиралью,
/// а не случайно: у соседних точек нет случайного разброса, значит, нет и пятен.
/// Вес — четыре числа: для точки сетки это доли L1 (как у Probe), для кластера важно только последнее.
/// </summary>
public sealed class ClusterLinks
{
    public const int Budget = 24;                   // столько мелких кластеров на строку; остальное — их крупным родителям
    private const float Infinity = 1e5f, Skin = 2e-3f;

    public int[] Start { get; }
    public int[] Target { get; }
    public Vector4[] Weight { get; }

    /// <summary>Доля неба, видная отсюда (0…1).</summary>
    public float[] Open { get; }

    /// <summary>Точка внутри стены (больше четверти лучей упёрлось в изнанку): верить ей нельзя.</summary>
    public bool[] Inside { get; }

    /// <summary>
    /// У точки сетки — сколько метров свободно до первой стены по +X, +Y, +Z (Plus) и −X, −Y, −Z (Minus). Шейдер по ним
    /// не берёт свет точки для поверхности за стеной: иначе он протекает сквозь тонкие стены и потолки (её комната 10.12).
    /// </summary>
    public (Vector3 Plus, Vector3 Minus)[] Free { get; private init; } = [];

    private ClusterLinks((int, Vector4)[][] rows, float[] open, bool[] inside)
    {
        Start = new int[rows.Length + 1];
        for (int i = 0; i < rows.Length; i++) Start[i + 1] = Start[i] + rows[i].Length;
        (Target, Weight) = (new int[Start[^1]], new Vector4[Start[^1]]);
        for (int i = 0; i < rows.Length; i++)
            for (int k = 0; k < rows[i].Length; k++) (Target[Start[i] + k], Weight[Start[i] + k]) = rows[i][k];
        (Open, Inside) = (open, inside);
    }

    /// <summary>Свет, приходящий на каждый мелкий кластер: лучи полусферой из его точек, вес — косинус. threads — сколько ядер занять; −1 — все.</summary>
    public static ClusterLinks Between(ClusterScene s, int rays, CancellationToken stop = default, int threads = -1)
    {
        var rows = new (int, Vector4)[s.Fine][];
        var (open, inside) = (new float[s.Fine], new bool[s.Fine]);
        Parallel.For(0, s.Fine, new ParallelOptions { CancellationToken = stop, MaxDegreeOfParallelism = threads }, c =>
        {
            // черновик — свой у потока и один и тот же: таблицу строят заново каждый раз, когда камера уходит далеко, и словарь
            // на каждый кластер давал мегабайты мусора (её профайлер 15.12: Entry, Int32[], Dictionary)
            var found = draft ??= [];
            found.Clear();
            int each = Math.Max(1, rays / ClusterScene.Samples);
            for (int p = 0; p < ClusterScene.Samples; p++)
                Cast(s, s.Points[c * ClusterScene.Samples + p], s.Normals[c], each, c * 31 + p, found, ref open[c], out _);
            open[c] /= ClusterScene.Samples;
            rows[c] = Squeeze(s, found, ClusterScene.Samples);
        });
        return new ClusterLinks(rows, open, inside);
    }

    [ThreadStatic] private static Dictionary<int, Vector4>? draft;         // точек — десятки тысяч, и камера едет: без мусора

    /// <summary>Свет в точках сетки: лучи во все стороны, вес — доли L1.</summary>
    public static ClusterLinks ForPoints(ClusterScene s, IReadOnlyList<Vector3> points, int rays, CancellationToken stop = default, int threads = -1)
    {
        var rows = new (int, Vector4)[points.Count][];
        var (open, inside, free) = (new float[points.Count], new bool[points.Count], new (Vector3, Vector3)[points.Count]);
        Parallel.For(0, points.Count, new ParallelOptions { CancellationToken = stop, MaxDegreeOfParallelism = threads }, i =>
        {
            var found = draft ??= [];
            found.Clear();
            Cast(s, points[i], null, rays, i, found, ref open[i], out int backs);
            inside[i] = backs > rays / 4;
            rows[i] = Squeeze(s, found, 1);
            free[i] = ProbeDenoise.Room(s.Tree, points[i]);
        });
        return new ClusterLinks(rows, open, inside) { Free = free };
    }



    /// <summary>rays лучей равномерной спиралью, повёрнутой на seed. normal — только полусфера над ним, вес — косинус.</summary>
    private static void Cast(ClusterScene s, Vector3 from, Vector3? normal, int rays, int seed, Dictionary<int, Vector4> found, ref float open, out int backs)
    {
        backs = 0;
        float shift = seed * .618034f % 1;
        for (int r = 0; r < rays; r++)
        {
            float y = 1 - 2 * (r + .5f) / rays, turn = MathF.Tau * ((r * .618034f + shift) % 1), side = MathF.Sqrt(MathF.Max(0, 1 - y * y));
            var way = new Vector3(MathF.Cos(turn) * side, y, MathF.Sin(turn) * side);
            Vector4 weight;
            if (normal is { } n)
            {
                float cos = Vector3.Dot(way, n);
                if (cos <= 0) continue;
                weight = new Vector4(0, 0, 0, 4 * cos / rays);          // E/π по равномерной сфере: 4/N · Σ L·cos
            }
            else weight = new Vector4(way * 2, 1) / rays;
            Hit(s, from, way, weight, found, ref open, ref backs);
        }
    }

    private static void Hit(ClusterScene s, Vector3 from, Vector3 way, Vector4 weight, Dictionary<int, Vector4> found, ref float open, ref int backs)
    {
        var hit = s.Tree.Cast(from + way * Skin, way, Infinity);
        if (hit.Triangle < 0)
        {
            var parts = ClusterScene.SkyParts(way);
            for (int k = 0; k < 3; k++)
                if (parts[k] > 0) Add(found, s.SkyTop + k, weight * parts[k]);
            open += weight.W;
            return;
        }
        var p = s.Scene.Points;
        if (Vector3.Dot(Vector3.Cross(p[hit.Triangle * 3 + 1] - p[hit.Triangle * 3], p[hit.Triangle * 3 + 2] - p[hit.Triangle * 3]), way) > 0)
            backs++;
        else if (s.At(from + way * hit.Distance, hit.Triangle) is var c and >= 0) Add(found, c, weight);
    }

    private static void Add(Dictionary<int, Vector4> found, int key, Vector4 weight) =>
        found[key] = found.TryGetValue(key, out var was) ? was + weight : weight;

    /// <summary>Мелкий кластер в черновике: его номер, вес и в каком порядке он попался (для ровной сортировки).</summary>
    private readonly record struct Found(int Key, Vector4 Weight, int Order);

    [ThreadStatic] private static List<Found>? fineDraft;
    [ThreadStatic] private static Dictionary<int, Vector4>? restDraft;

    /// <summary>По весу |W| — тяжёлые первыми; при равном весе — как попались (так сортировал прежний OrderByDescending).</summary>
    private static readonly Comparison<Found> Heavier = (a, b) =>
    {
        int byWeight = MathF.Abs(b.Weight.W).CompareTo(MathF.Abs(a.Weight.W));
        return byWeight != 0 ? byWeight : a.Order.CompareTo(b.Order);
    };

    /// <summary>
    /// Самые весомые мелкие кластеры остаются, остальные отдают вес своим крупным родителям: таблица маленькая, свет не теряется.
    /// Черновики — свои у каждого потока и одни и те же: зовут на каждую точку, пока камера едет. На LINQ это было
    /// 30 МБ мусора за кадр (её профайлер 14.12, «Кто сорит»: KeyValuePair, Entry, ValueTuple).
    /// </summary>
    private static (int, Vector4)[] Squeeze(ClusterScene s, Dictionary<int, Vector4> found, int share)
    {
        var fine = fineDraft ??= [];
        var rest = restDraft ??= [];
        fine.Clear();
        rest.Clear();
        foreach (var (key, weight) in found)
        {
            if (key < s.Fine)
                fine.Add(new Found(key, weight, fine.Count));
            else
                rest[key] = weight;
        }
        fine.Sort(Heavier);
        for (int i = Budget; i < fine.Count; i++)
            Add(rest, s.Parent[fine[i].Key], fine[i].Weight);
        int kept = Math.Min(Budget, fine.Count);
        var row = new (int, Vector4)[kept + rest.Count];
        for (int i = 0; i < kept; i++)
            row[i] = (fine[i].Key, fine[i].Weight / share);
        int n = kept;
        foreach (var (key, weight) in rest)
            row[n++] = (key, weight / share);
        return row;
    }
}
