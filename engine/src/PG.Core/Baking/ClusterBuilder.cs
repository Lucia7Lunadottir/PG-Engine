using System.Numerics;

namespace PG.Core.Baking;

/// <summary>
/// Собирает кластеры: ключ — сторона и клетка, куда попал кусок поверхности. Большие треугольники (стена из растянутого куба —
/// два треугольника на десять метров) сначала делятся на куски не больше клетки: иначе вся стена была бы одним кластером.
/// </summary>
internal sealed class Builder(BakeScene scene, float fine, float coarse)
{
    /// <summary>
    /// Кусок поверхности в кластере: его середина, треугольник, площадь и нормаль. У крупного кластера кусок — его мелкий
    /// кластер: Middle — первый кусок мелкого, Triangle — номер мелкого.
    /// </summary>
    internal readonly record struct Bit(Vector3 Middle, int Triangle, float Area, Vector3 Normal);

    private const int Deepest = 14;

    internal sealed class Part
    {
        public Vector3 Normal, Color, Glow;
        public float Area;
        public int Parent;
        // один список на кластер, а не два (середины отдельно): таблицу строят заново, пока камера летит, и каждый список
        // — мусор, из-за которого кадр ждёт сборщика (её профайлер 16.12)
        public readonly List<Bit> Bits = [];

        /// <summary>Первый кусок: из него проверяют, видит ли кластер другой кусок.</summary>
        public Vector3 Seed => Bits[0].Middle;
    }

    private const float Lift = .05f;               // луч «вижу ли тот кусок» идёт чуть над поверхностью

    /// <summary>После <see cref="Separate"/>: клетка -> кластеры в ней (обычно один; два — если между ними стена).</summary>
    public Dictionary<(int, int, int, int), int[]> Groups { get; private set; } = [];

    public readonly List<Part> Fine = [], Coarse = [];
    public readonly Dictionary<(int, int, int, int), int> FineKeys = [];

    public float Size => fine;

    public void Add(int t, Vector3 low, Vector3 high)
    {
        var (a, b, c) = (scene.Points[t * 3], scene.Points[t * 3 + 1], scene.Points[t * 3 + 2]);
        var cross = Vector3.Cross(b - a, c - a);
        if (cross.LengthSquared() < 1e-16f) return;
        var normal = Vector3.Normalize(cross);
        Piece(t, a, b, c, normal, ClusterScene.Side(normal), low, high, 0);
    }

    private void Piece(int t, Vector3 a, Vector3 b, Vector3 c, Vector3 normal, int side, Vector3 low, Vector3 high, int depth)
    {
        var (min, max) = (Vector3.Min(a, Vector3.Min(b, c)), Vector3.Max(a, Vector3.Max(b, c)));
        if (max.X < low.X || max.Y < low.Y || max.Z < low.Z || min.X > high.X || min.Y > high.Y || min.Z > high.Z) return;     // кусок вне области — дальше не дробим
        float longest = MathF.Max((b - a).LengthSquared(), MathF.Max((c - b).LengthSquared(), (a - c).LengthSquared()));
        if (longest > fine * fine && depth < Deepest)
        {
            var (ab, bc, ca) = ((a + b) / 2, (b + c) / 2, (c + a) / 2);
            Piece(t, a, ab, ca, normal, side, low, high, depth + 1);
            Piece(t, ab, b, bc, normal, side, low, high, depth + 1);
            Piece(t, ca, bc, c, normal, side, low, high, depth + 1);
            Piece(t, ab, bc, ca, normal, side, low, high, depth + 1);
            return;
        }
        var middle = (a + b + c) / 3;
        if (Vector3.Clamp(middle, low, high) != middle) return;
        float area = Vector3.Cross(b - a, c - a).Length() / 2;
        var part = Fine[Find(FineKeys, Fine, Key(middle, side, fine))];
        part.Bits.Add(new Bit(middle, t, area, normal));
    }

    /// <summary>
    /// Толщина слоя поперёк поверхности. Клетка 1,5 м, а стены и перекрытия тоньше: без слоёв пол комнаты (1,1 м) и земля
    /// за стеной (0,67 м) — оба «вверх» — попадали в один кластер, и он светил в закрытую комнату небом с улицы (её комната 10.12).
    /// </summary>
    public const float Slab = .25f;

    /// <summary>Клетка: вдоль поверхности — size, поперёк неё (по оси стороны) — Slab.</summary>
    public static (int, int, int, int) Key(Vector3 at, int side, float size)
    {
        int axis = side / 2;
        int Cell(float v, int a) => (int)MathF.Floor(v / (a == axis ? Slab : size));
        return (Cell(at.X, 0), Cell(at.Y, 1), Cell(at.Z, 2), side);
    }

    private static int Find(Dictionary<(int, int, int, int), int> keys, List<Part> parts, (int, int, int, int) key)
    {
        if (keys.TryGetValue(key, out int id)) return id;
        keys[key] = parts.Count;
        parts.Add(new Part());
        return parts.Count - 1;
    }

    /// <summary>
    /// Клетка 1,5 м бывает шире стены: пол комнаты и тот же пол снаружи (её комната 10.12, куб пола шире стен) — одна клетка, одна
    /// сторона, одна высота. Делим куски клетки на группы, которые видят друг друга; стена между ними — разные кластеры, и свет
    /// улицы в комнату не попадает. Крупные «родители» делятся так же — по первым кускам своих кластеров.
    /// </summary>
    public void Separate(RayTree tree, ParallelOptions cores)
    {
        // клетки друг от друга не зависят: каждая делится на своём ядре (её 10.12: 3,8 с из 9 пересборки на одном ядре);
        // порядок клеток тот же, что был, — номера кластеров не зависят от того, какое ядро закончило первым
        var cells = FineKeys.ToArray();
        var split = new Part[cells.Length][];
        Parallel.For(0, cells.Length, cores, n => split[n] = Split(tree, Fine[cells[n].Value]));
        var (fineParts, groups) = (new List<Part>(), new Dictionary<(int, int, int, int), int[]>());
        for (int n = 0; n < cells.Length; n++)
        {
            var ids = new int[split[n].Length];
            for (int k = 0; k < ids.Length; k++) ids[k] = fineParts.Count + k;
            groups[cells[n].Key] = ids;
            fineParts.AddRange(split[n]);
        }
        Groups = groups;
        Fine.Clear();
        Fine.AddRange(fineParts);
        Coarse.Clear();
        Parents(tree, cores);
    }

    /// <summary>
    /// Куски одной клетки — по группам, которые видят друг друга: кусок идёт в первую группу, которую видит. Именно первую:
    /// кусок пола у стены бывает виден из обеих групп (внутри и снаружи), и другой порядок проверки (пробовали 10.12 ради
    /// скорости) склеивал их — свет улицы протекал в её комнату.
    /// </summary>
    private Part[] Split(RayTree tree, Part old)
    {
        // обычная клетка — без стены внутри: все куски видят первый, группа одна, и это сама клетка — ничего не копируем
        if (Whole(tree, old))
        {
            foreach (var bit in old.Bits) Weigh(old, bit);
            return [old];
        }
        var made = new List<Part>();
        foreach (var bit in old.Bits)
        {
            var home = FirstSeeing(tree, made, bit.Middle, bit.Normal);
            if (home is null) made.Add(home = new Part());
            Weigh(home, bit);
            home.Bits.Add(bit);
        }
        return [.. made];
    }

    /// <summary>Все куски клетки видят её первый кусок: делить нечего.</summary>
    private static bool Whole(RayTree tree, Part part)
    {
        var seed = part.Seed;
        foreach (var bit in part.Bits)
            if (!Sees(tree, seed, bit.Middle, bit.Normal)) return false;
        return true;
    }

    /// <summary>Первая группа, из первого куска которой видно это место; ни одной — null.</summary>
    private static Part? FirstSeeing(RayTree tree, List<Part> groups, Vector3 place, Vector3 normal)
    {
        foreach (var group in groups)
            if (Sees(tree, group.Seed, place, normal)) return group;
        return null;
    }

    /// <summary>Кусок добавляет кластеру свою долю нормали, цвета, свечения и площади.</summary>
    private void Weigh(Part home, Bit bit)
    {
        home.Normal += bit.Normal * bit.Area;
        home.Color += scene.Colors[bit.Triangle] * bit.Area;
        if (scene.Glows is { } glows) home.Glow += glows[bit.Triangle] * bit.Area;
        home.Area += bit.Area;
    }

    /// <summary>Крупные кластеры: клетки крупнее, каждая — на своём ядре; номера — по порядку клеток, как без ядер.</summary>
    private void Parents(RayTree tree, ParallelOptions cores)
    {
        var cells = new Dictionary<(int, int, int, int), List<int>>();
        var order = new List<List<int>>();
        for (int i = 0; i < Fine.Count; i++)
        {
            var key = Key(Fine[i].Seed, ClusterScene.Side(Fine[i].Bits[0].Normal), coarse);
            if (!cells.TryGetValue(key, out var list))
            {
                cells[key] = list = [];
                order.Add(list);
            }
            list.Add(i);
        }
        var made = new List<Part>[order.Count];
        Parallel.For(0, order.Count, cores, n => made[n] = Gather(tree, order[n]));
        for (int n = 0; n < order.Count; n++)
        {
            for (int k = 0; k < made[n].Count; k++)
                foreach (var child in made[n][k].Bits)                         // в Bits крупного — номера его мелких
                    Fine[child.Triangle].Parent = Coarse.Count + k;
            Coarse.AddRange(made[n]);
        }
    }

    /// <summary>Мелкие кластеры одной крупной клетки — по крупным, которые видят друг друга.</summary>
    private List<Part> Gather(RayTree tree, List<int> children)
    {
        var result = new List<Part>();
        foreach (int i in children)
        {
            var (seed, normal) = (Fine[i].Seed, Fine[i].Bits[0].Normal);
            var home = FirstSeeing(tree, result, seed, normal);                // первый видимый, как в Split
            if (home is null) result.Add(home = new Part());
            home.Area += Fine[i].Area;
            home.Bits.Add(new Bit(seed, i, 0, normal));
        }
        return result;
    }

    /// <summary>Виден ли кусок b из куска a: прямая чуть над поверхностью ничем не перекрыта.</summary>
    public static bool Sees(RayTree tree, Vector3 a, Vector3 b, Vector3 normal)
    {
        var (from, to) = (a + normal * Lift, b + normal * Lift);
        float distance = Vector3.Distance(from, to);
        return distance < 1e-4f || !tree.Blocked(from, (to - from) / distance, distance);
    }

    public Vector3[] Normals() => [.. Fine.Select(p => p.Normal.LengthSquared() > 1e-12f ? Vector3.Normalize(p.Normal) : Vector3.UnitY)];

    public Vector3[] Albedo() => [.. Fine.Select(p => p.Color / p.Area)];

    public Vector3[] Glow() => [.. Fine.Select(p => p.Glow / p.Area)];

    public float[] Areas() => [.. Fine.Select(p => p.Area), .. Coarse.Select(p => p.Area)];

    public int[] Parents() => [.. Fine.Select(p => Fine.Count + p.Parent)];

    /// <summary>
    /// count точек на кластер для ламп, разнесённых по нему как можно дальше друг от друга (самая дальняя от уже выбранных).
    /// Раньше брались куски по порядку их нарезки — точки стояли кучкой, и край круга прожектора делал кластер то светлым,
    /// то тёмным целиком: отражённый свет ложился пятнами (её 10.12: «шум в SpotLight остался»).
    /// </summary>
    public Vector3[] Spread(Vector3[] normals, float skin, int count)
    {
        var result = new Vector3[Fine.Count * count];
        float[] near = [];                          // до ближайшей выбранной точки; один на все кластеры, а не свой у каждого
        for (int c = 0; c < Fine.Count; c++)
        {
            var pieces = Fine[c].Bits;
            if (near.Length < pieces.Count) near = new float[pieces.Count * 2];
            Array.Fill(near, float.MaxValue, 0, pieces.Count);
            int pick = 0;
            for (int s = 0; s < count; s++)
            {
                var chosen = pieces[pick].Middle;
                result[c * count + s] = chosen + normals[c] * skin;
                int farthest = 0;
                for (int i = 0; i < pieces.Count; i++)
                {
                    near[i] = MathF.Min(near[i], Vector3.DistanceSquared(pieces[i].Middle, chosen));
                    if (near[i] > near[farthest]) farthest = i;         // первая из самых дальних
                }
                pick = farthest;
            }
        }
        return result;
    }

    /// <summary>По ClusterScene.Samples точек на кластер, разнесённых по нему: прожектор задевает кластер краем — свет посчитан честнее.</summary>
    public Vector3[] Points(Vector3[] normals, float skin)
    {
        var result = new Vector3[Fine.Count * ClusterScene.Samples];
        for (int c = 0; c < Fine.Count; c++)
        {
            var pieces = Fine[c].Bits;
            for (int s = 0; s < ClusterScene.Samples; s++)
                result[c * ClusterScene.Samples + s] = pieces[s * pieces.Count / ClusterScene.Samples].Middle + normals[c] * skin;
        }
        return result;
    }
}
