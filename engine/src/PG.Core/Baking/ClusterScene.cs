using System.Numerics;

namespace PG.Core.Baking;

/// <summary>
/// Поверхность сцены, разбитая на кластеры — участки размером около Size метров, повёрнутые в одну сторону (её идея 10.12,
/// так же устроен Enlighten). Свет между ними разносится по заранее посчитанной таблице (<see cref="ClusterLinks"/>), без лучей в кадре.
/// У каждого кластера есть «родитель» — кластер вчетверо крупнее: в него уходят слабые связи, чтобы таблица была маленькой,
/// а свет при этом не терялся.
/// </summary>
public sealed class ClusterScene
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
    private readonly float size;

    private ClusterScene(BakeScene scene, RayTree tree, Builder made)
    {
        (Scene, Tree, Fine, Coarse, keys, size) = (scene, tree, made.Fine.Count, made.Coarse.Count, made.Groups, made.Size);
        seeds = [.. made.Fine.Select(p => p.Pieces[0])];
        Normals = made.Normals();
        (Albedo, Glow, Area, Parent, Points) = (made.Albedo(), made.Glow(), made.Areas(), made.Parents(), made.Points(Normals, Skin));
        LightPoints = made.Spread(Normals, Skin, LightSamples);
        Neighbours = FindNeighbours(made);
    }

    /// <summary>Кластер, куда попал луч: по месту попадания и стороне треугольника; −1 — вне области.</summary>
    public int At(Vector3 point, int triangle)
    {
        var p = Scene.Points;
        var normal = Vector3.Cross(p[triangle * 3 + 1] - p[triangle * 3], p[triangle * 3 + 2] - p[triangle * 3]);
        var (x, y, z, side) = Builder.Key(point, Side(normal), size);
        var unit = Vector3.Normalize(normal);
        if (keys.TryGetValue((x, y, z, side), out var ids) && Pick(ids, point, unit) is var id and >= 0) return id;
        // кусок записан в клетку своей середины, а край его заходит в соседнюю: ищем рядом. Поперёк поверхности — ближние слои
        // первыми и не дальше Reach: наклонный кусок уходит на несколько слоёв, а параллельный пол за стеной — нет
        int axis = side / 2;
        for (int d = 0; d <= Reach; d++)
            for (int sign = -1; sign <= 1; sign += 2)
            {
                if (d == 0 && sign > 0) continue;
                for (int u = -1; u <= 1; u++)
                    for (int v = -1; v <= 1; v++)
                    {
                        var shift = axis switch { 0 => (d * sign, u, v), 1 => (u, d * sign, v), _ => (u, v, d * sign) };
                        if (keys.TryGetValue((x + shift.Item1, y + shift.Item2, z + shift.Item3, side), out ids) && Pick(ids, point, unit) is var near and >= 0) return near;
                    }
            }
        return -1;
    }

    private int[][] FindNeighbours(Builder made)
    {
        var where = new (int, int, int, int)[Fine];
        foreach (var (key, ids) in keys)
            foreach (int id in ids) where[id] = key;
        var result = new int[Fine][];
        Parallel.For(0, Fine, c =>
        {
            var (x, y, z, side) = where[c];
            int axis = side / 2;
            var found = new List<int>();
            for (int a = -1; a <= 1; a++)
                for (int b = -1; b <= 1; b++)
                    for (int d = -1; d <= 1; d++)
                    {
                        var (dx, dy, dz) = axis switch { 0 => (d, a, b), 1 => (a, d, b), _ => (a, b, d) };
                        if (!keys.TryGetValue((x + dx, y + dy, z + dz, side), out var ids)) continue;
                        foreach (int other in ids)
                            if (other != c && Builder.Sees(Tree, seeds[c], seeds[other], Normals[c])) found.Add(other);
                    }
            result[c] = [.. found];
        });
        return result;
    }

    /// <summary>Кластер клетки, который видно из точки: в клетке их несколько, только если между ними стена.</summary>
    private int Pick(int[] ids, Vector3 point, Vector3 normal)
    {
        if (ids.Length == 1) return ids[0];
        foreach (int id in ids)
            if (Builder.Sees(Tree, seeds[id], point, normal)) return id;
        return -1;
    }

    /// <summary>Кластеры треугольников, лежащих в коробке low…high. size — сторона мелкого кластера.</summary>
    public static ClusterScene Make(BakeScene scene, Vector3 low, Vector3 high, float size)
    {
        var made = new Builder(scene, size, size * Coarser);
        for (int t = 0; t < scene.Points.Length / 3; t++) made.Add(t, low, high);
        var tree = new RayTree(scene.Points);
        made.Separate(tree);                        // клетка шире стены: куски по разные стороны — разные кластеры
        return new ClusterScene(scene, tree, made);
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
