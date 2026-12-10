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
    public const int Samples = 4;                   // сколько точек кластера освещают лампы: прожектор задевает его краем
    private const int Coarser = 4;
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

    private readonly Dictionary<(int, int, int, int), int> keys;
    private readonly float size;

    private ClusterScene(BakeScene scene, RayTree tree, Builder made)
    {
        (Scene, Tree, Fine, Coarse, keys, size) = (scene, tree, made.Fine.Count, made.Coarse.Count, made.FineKeys, made.Size);
        Normals = made.Normals();
        (Albedo, Glow, Area, Parent, Points) = (made.Albedo(), made.Glow(), made.Areas(), made.Parents(), made.Points(Normals, Skin));
    }

    /// <summary>Кластер, куда попал луч: по месту попадания и стороне треугольника; −1 — вне области.</summary>
    public int At(Vector3 point, int triangle)
    {
        var p = Scene.Points;
        var normal = Vector3.Cross(p[triangle * 3 + 1] - p[triangle * 3], p[triangle * 3 + 2] - p[triangle * 3]);
        var (x, y, z, side) = Builder.Key(point, Side(normal), size);
        if (keys.TryGetValue((x, y, z, side), out int id)) return id;
        // кусок записан в клетку своей середины, а край его заходит в соседнюю: ищем рядом
        for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
                for (int dz = -1; dz <= 1; dz++)
                    if (keys.TryGetValue((x + dx, y + dy, z + dz, side), out id)) return id;
        return -1;
    }

    /// <summary>Кластеры треугольников, лежащих в коробке low…high. size — сторона мелкого кластера.</summary>
    public static ClusterScene Make(BakeScene scene, Vector3 low, Vector3 high, float size)
    {
        var made = new Builder(scene, size, size * Coarser);
        for (int t = 0; t < scene.Points.Length / 3; t++) made.Add(t, low, high);
        return new ClusterScene(scene, new RayTree(scene.Points), made);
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
