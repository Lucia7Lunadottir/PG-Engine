using System.Numerics;

namespace PG.Core.Baking;

/// <summary>
/// Поверхность сцены, разбитая на кластеры — участки размером около Size метров, повёрнутые в одну сторону (её идея 10.12,
/// так же устроен Enlighten). Свет между ними разносится по заранее посчитанной таблице (<see cref="ClusterLinks"/>), без лучей в кадре.
/// У каждого кластера есть «родитель» — кластер вчетверо крупнее: в него уходят слабые связи, чтобы таблица была маленькой,
/// а свет при этом не терялся.
/// </summary>
public sealed partial class ClusterScene
{
    public const int Samples = 4;                   // из скольких точек кластера смотрят лучи таблицы
    public const int LightSamples = 12;             // сколько точек кластера освещают лампы: прожектор задевает его краем
    private const int Coarser = 4, Reach = 2;     // Reach — на сколько слоёв (Builder.Slab) поперёк поверхности искать её кусок
    private const float Skin = 2e-3f;

    public RayTree Tree { get; }
    public BakeScene Scene { get; }

    /// <summary>Мелких кластеров; за ними в общем списке — крупные, а в самом конце — три «кластера неба»: верх, горизонт, низ.</summary>
    public int Fine { get; }
    public int Count => Fine + Coarse + 3;
    public int Coarse { get; }
    public int SkyTop => Fine + Coarse;

    public Vector3[] Normals { get; }
    public Vector3[] Albedo { get; }
    public Vector3[] Glow { get; }
    public float[] Area { get; }
    public int[] Parent { get; }
    public Vector3[] Points { get; }               // по Samples точек на мелкий кластер, чуть над поверхностью
    public Vector3[] LightPoints { get; }          // по LightSamples точек, разнесённых по кластеру: их освещают лампы

    /// <summary>Соседи мелкого кластера на той же поверхности (клетка рядом, та же сторона), которых он видит: для шумоподавителя.</summary>
    public int[][] Neighbours { get; }

    private readonly Dictionary<(int, int, int, int), int[]> keys;
    private readonly Vector3[] seeds;              // первый кусок каждого мелкого кластера: из него проверяем, тот ли это кластер
    private readonly HashSet<long> owns;           // (кластер, треугольник): из каких треугольников сложен кластер
    private readonly ClusterRings rings;

    private ClusterScene(BakeScene scene, RayTree tree, Builder made, ParallelOptions cores)
    {
        (Scene, Tree, Fine, Coarse, keys, rings) = (scene, tree, made.Fine.Count, made.Coarse.Count, made.Groups, made.Rings);
        seeds = new Vector3[Fine];
        owns = new HashSet<long>(made.Fine.Sum(p => p.Bits.Count));      // сразу нужного размера: не растёт по дороге, не сорит
        for (int id = 0; id < Fine; id++)
        {
            seeds[id] = made.Fine[id].Seed;
            foreach (var bit in made.Fine[id].Bits) owns.Add(Own(id, bit.Triangle));
        }
        Normals = made.Normals();
        (Albedo, Glow, Area, Parent, Points) = (made.Albedo(), made.Glow(), made.Areas(), made.Parents(), made.Points(Normals, Skin));
        LightPoints = made.Spread(Normals, Skin, LightSamples);
        Neighbours = FindNeighbours(cores);
    }

    private static long Own(int cluster, int triangle) => (long)cluster << 32 | (uint)triangle;

    /// <summary>
    /// Кластер, куда попал луч: по месту попадания и стороне треугольника; −1 — вне области. Сначала — кластеры клетки, сложенные
    /// из этого же треугольника (один — он и есть, без лучей); луч «вижу ли» — только если треугольник поделён стеной между
    /// двумя кластерами клетки (пол её комнаты). Раньше лучи шли на каждое попадание: 44 с процессора из пересборки (её 10.12).
    /// </summary>
    public int At(Vector3 point, int triangle)
    {
        var p = Scene.Points;
        var normal = Vector3.Cross(p[triangle * 3 + 1] - p[triangle * 3], p[triangle * 3 + 2] - p[triangle * 3]);
        var unit = Vector3.Normalize(normal);
        int ring = rings.Of(point);
        // кусок записан в кольцо своей середины, а попасть луч мог в его край по ту сторону границы колец
        int found = Near(point, unit, triangle, ring);
        if (found < 0 && ring > 0) found = Near(point, unit, triangle, ring - 1);
        if (found < 0 && ring < rings.Reaches.Count) found = Near(point, unit, triangle, ring + 1);
        return found;
    }

    /// <summary>Кластер этого треугольника в клетке точки кольца ring или в соседних клетках; −1 — нет.</summary>
    private int Near(Vector3 point, Vector3 unit, int triangle, int ring)
    {
        var (x, y, z, side) = rings.Key(point, Side(unit), ring, rings.SizeOf(ring));
        if (keys.TryGetValue((x, y, z, side), out var ids) && Choose(ids, point, unit, triangle) is var id and >= 0)
            return id;
        // кусок записан в клетку своей середины, а край его заходит в соседнюю: ищем рядом. Поперёк поверхности — ближние слои
        // первыми и не дальше Reach: наклонный кусок уходит на несколько слоёв, а параллельный пол за стеной — нет
        int axis = ClusterRings.Axis(side);
        for (int d = 0; d <= Reach; d++)
            for (int sign = -1; sign <= 1; sign += 2)
            {
                if (d == 0 && sign > 0) continue;
                for (int u = -1; u <= 1; u++)
                    for (int v = -1; v <= 1; v++)
                    {
                        var shift = axis switch { 0 => (d * sign, u, v), 1 => (u, d * sign, v), _ => (u, v, d * sign) };
                        if (keys.TryGetValue((x + shift.Item1, y + shift.Item2, z + shift.Item3, side), out ids) && Choose(ids, point, unit, triangle) is var near and >= 0)
                            return near;
                    }
            }
        return -1;
    }

    private static readonly (int, int, int)[] Around = [.. from a in new[] { -1, 0, 1 } from b in new[] { -1, 0, 1 } from d in new[] { -1, 0, 1 } select (a, b, d)];

    [ThreadStatic] private static List<int>? nearDraft;

    private int[][] FindNeighbours(ParallelOptions cores)
    {
        var where = new (int, int, int, int)[Fine];
        foreach (var (key, ids) in keys)
            foreach (int id in ids) where[id] = key;
        var result = new int[Fine][];
        Parallel.For(0, Fine, cores, c =>
        {
            var (x, y, z, side) = where[c];
            int axis = ClusterRings.Axis(side);
            var found = nearDraft ??= [];           // черновик — свой у потока и один и тот же, а не список на кластер
            found.Clear();
            foreach (var (a, b, d) in Around)
            {
                var (dx, dy, dz) = axis switch { 0 => (d, a, b), 1 => (a, d, b), _ => (a, b, d) };
                if (!keys.TryGetValue((x + dx, y + dy, z + dz, side), out var ids)) continue;
                foreach (int other in ids)
                    if (other != c && Builder.Sees(Tree, seeds[c], seeds[other], Normals[c]))
                        found.Add(other);
            }
            result[c] = [.. found];
        });
        return result;
    }

    /// <summary>Из кластеров клетки — сложенный из этого треугольника; таких несколько — видимый из точки; ни одного — −1.</summary>
    private int Choose(int[] ids, Vector3 point, Vector3 normal, int triangle)
    {
        int found = -1, count = 0;
        foreach (int id in ids)
            if (owns.Contains(Own(id, triangle))) (found, count) = (id, count + 1);
        if (count == 1) return found;
        if (count == 0) return -1;
        foreach (int id in ids)
            if (owns.Contains(Own(id, triangle)) && Builder.Sees(Tree, seeds[id], point, normal)) return id;
        return -1;
    }

    /// <summary>Кластеры одного размера на всю коробку.</summary>
    public static ClusterScene Make(BakeScene scene, Vector3 low, Vector3 high, float size, int threads = -1) =>
        Make(scene, low, high, ClusterRings.Single(size), threads);

    /// <summary>
    /// Кластеры треугольников, лежащих в коробке low…high. rings — размер мелкого кластера по кольцам вокруг камеры.
    /// threads — сколько ядер занять; −1 — все (сцену поправили, ждать некогда). Камера просто улетела далеко — прежний свет
    /// ещё горит, и пересборка не должна отбирать ядра у кадра (её профайлер 16.12).
    /// </summary>
    public static ClusterScene Make(BakeScene scene, Vector3 low, Vector3 high, ClusterRings rings, int threads = -1)
    {
        var cores = PG.Core.BackgroundWork.Options(threads);
        var made = new Builder(scene, rings, Coarser);
        for (int t = 0; t < scene.Points.Length / 3; t++) made.Add(t, low, high);
        var tree = scene.Tree;                      // одно на сцену: при пересборке таблицы оно уже готово
        made.Separate(tree, cores);                        // клетка шире стены: куски по разные стороны — разные кластеры
        return new ClusterScene(scene, tree, made, cores);
    }

    /// <summary>Куда смотрит треугольник: одна из шести сторон. Стена и пол рядом — разные кластеры.</summary>
    public static int Side(Vector3 normal)
    {
        var a = Vector3.Abs(normal);
        return a.X >= a.Y && a.X >= a.Z ? (normal.X > 0 ? 0 : 1) : a.Y >= a.Z ? (normal.Y > 0 ? 2 : 3) : (normal.Z > 0 ? 4 : 5);
    }

    /// <summary>Свет неба по направлению луча — как SceneBaker и шейдер PgLive: доли верха, горизонта и низа.</summary>
    public static Vector3 SkyParts(Vector3 way)
    {
        if (way.Y >= 0)
        {
            float up = MathF.Pow(way.Y, .55f);
            return new Vector3(up, 1 - up, 0);
        }
        float down = MathF.Min(1, -way.Y * 6);
        return new Vector3(0, 1 - down, down);
    }
}
