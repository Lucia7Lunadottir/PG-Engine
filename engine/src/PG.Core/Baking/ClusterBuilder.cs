using System.Numerics;

namespace PG.Core.Baking;

/// <summary>
/// Собирает кластеры: ключ — сторона и клетка, куда попал кусок поверхности. Большие треугольники (стена из растянутого куба —
/// два треугольника на десять метров) сначала делятся на куски не больше клетки: иначе вся стена была бы одним кластером.
/// </summary>
internal sealed class Builder(BakeScene scene, float fine, float coarse)
{
    private const int Deepest = 14;

    internal sealed class Part
    {
        public Vector3 Normal, Color, Glow;
        public float Area;
        public int Parent;
        public readonly List<Vector3> Pieces = [];       // середины кусков: из них выбираются точки для ламп
        public readonly List<(int Triangle, float Area, Vector3 Normal)> Bits = [];     // откуда кусок: его треугольник, площадь, нормаль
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
        part.Pieces.Add(middle);
        part.Bits.Add((t, area, normal));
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
    public void Separate(RayTree tree)
    {
        // клетки друг от друга не зависят: каждая делится на своём ядре (её 10.12: 3,8 с из 9 пересборки на одном ядре);
        // порядок клеток тот же, что был, — номера кластеров не зависят от того, какое ядро закончило первым
        var cells = FineKeys.ToArray();
        var split = new List<Part>[cells.Length];
        Parallel.For(0, cells.Length, n => split[n] = Split(tree, Fine[cells[n].Value]));
        var (fineParts, groups) = (new List<Part>(), new Dictionary<(int, int, int, int), int[]>());
        for (int n = 0; n < cells.Length; n++)
        {
            groups[cells[n].Key] = [.. Enumerable.Range(fineParts.Count, split[n].Count)];
            fineParts.AddRange(split[n]);
        }
        Groups = groups;
        Fine.Clear();
        Fine.AddRange(fineParts);
        Coarse.Clear();
        Parents(tree);
    }

    /// <summary>
    /// Куски одной клетки — по группам, которые видят друг друга: кусок идёт в первую группу, которую видит. Именно первую:
    /// кусок пола у стены бывает виден из обеих групп (внутри и снаружи), и другой порядок проверки (пробовали 10.12 ради
    /// скорости) склеивал их — свет улицы протекал в её комнату.
    /// </summary>
    private List<Part> Split(RayTree tree, Part old)
    {
        var made = new List<Part>();
        for (int i = 0; i < old.Pieces.Count; i++)
        {
            var (t, area, normal) = old.Bits[i];
            var home = made.Find(p => Sees(tree, p.Pieces[0], old.Pieces[i], normal));
            if (home is null) made.Add(home = new Part());
            home.Normal += normal * area;
            home.Color += scene.Colors[t] * area;
            if (scene.Glows is { } glows) home.Glow += glows[t] * area;
            home.Area += area;
            home.Pieces.Add(old.Pieces[i]);
            home.Bits.Add(old.Bits[i]);
        }
        return made;
    }

    /// <summary>Крупные кластеры: клетки крупнее, каждая — на своём ядре; номера — по порядку клеток, как без ядер.</summary>
    private void Parents(RayTree tree)
    {
        var cells = new Dictionary<(int, int, int, int), List<int>>();
        var order = new List<List<int>>();
        for (int i = 0; i < Fine.Count; i++)
        {
            var key = Key(Fine[i].Pieces[0], ClusterScene.Side(Fine[i].Bits[0].Normal), coarse);
            if (!cells.TryGetValue(key, out var list))
            {
                cells[key] = list = [];
                order.Add(list);
            }
            list.Add(i);
        }
        var made = new List<Part>[order.Count];
        Parallel.For(0, order.Count, n => made[n] = Gather(tree, order[n]));
        for (int n = 0; n < order.Count; n++)
        {
            foreach (var part in made[n])
                foreach (int child in part.Bits.Select(b => b.Triangle))       // в Bits крупного — номера его мелких
                    Fine[child].Parent = Coarse.Count + made[n].IndexOf(part);
            Coarse.AddRange(made[n]);
        }
    }

    /// <summary>Мелкие кластеры одной крупной клетки — по крупным, которые видят друг друга.</summary>
    private List<Part> Gather(RayTree tree, List<int> children)
    {
        var result = new List<Part>();
        foreach (int i in children)
        {
            var (seed, normal) = (Fine[i].Pieces[0], Fine[i].Bits[0].Normal);
            var home = result.Find(c => Sees(tree, c.Pieces[0], seed, normal));        // первый видимый, как в Split
            if (home is null)
            {
                result.Add(home = new Part());
                home.Pieces.Add(seed);
            }
            home.Area += Fine[i].Area;
            home.Bits.Add((i, 0, normal));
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
        for (int c = 0; c < Fine.Count; c++)
        {
            var pieces = Fine[c].Pieces;
            var near = new float[pieces.Count];
            Array.Fill(near, float.MaxValue);
            int pick = 0;
            for (int s = 0; s < count; s++)
            {
                result[c * count + s] = pieces[pick] + normals[c] * skin;
                for (int i = 0; i < pieces.Count; i++)
                    near[i] = MathF.Min(near[i], Vector3.DistanceSquared(pieces[i], pieces[pick]));
                pick = Array.IndexOf(near, near.Max());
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
            var pieces = Fine[c].Pieces;
            for (int s = 0; s < ClusterScene.Samples; s++)
                result[c * ClusterScene.Samples + s] = pieces[s * pieces.Count / ClusterScene.Samples] + normals[c] * skin;
        }
        return result;
    }
}
