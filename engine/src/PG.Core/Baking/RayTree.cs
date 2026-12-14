using System.Numerics;

namespace PG.Core.Baking;

/// <summary>Куда попал луч: расстояние и номер треугольника; меньше нуля — никуда.</summary>
public readonly record struct TreeHit(float Distance, int Triangle);

/// <summary>
/// Треугольники сцены, разложенные по коробкам (BVH): луч проверяет десятки треугольников, а не миллион.
/// Быстрее (её 10.12: «оптимизации», пересборка Clusters — это миллионы лучей): коробки — массив, а не список (тот копировал
/// коробку на каждое обращение); первой обходится половина, в сторону которой летит луч, — ближнее попадание находится раньше
/// и отсекает дальние коробки; треугольники листа лежат подряд с готовыми рёбрами.
/// </summary>
public sealed class RayTree
{
    private const int Leaf = 4, Deepest = 64;

    private struct Box { public Vector3 Low, High; public int First, Count, Right, Axis; }

    private readonly Vector3[] points;
    private readonly int[] order;
    private float[] keys;           // только пока строится: по чему сортировать (сортировка по массиву чисел — в разы быстрее сравнителя)
    private List<Box>? growing = [];
    private readonly Box[] boxes;
    private readonly Vector3[] corner, edge1, edge2;   // по порядку листьев: вершина a и рёбра b−a, c−a

    /// <summary>По три точки на треугольник.</summary>
    public RayTree(Vector3[] points)
    {
        this.points = points;
        order = Enumerable.Range(0, points.Length / 3).ToArray();
        var centers = new Vector3[order.Length];
        for (int i = 0; i < centers.Length; i++)
            centers[i] = (points[i * 3] + points[i * 3 + 1] + points[i * 3 + 2]) / 3;
        keys = new float[order.Length];
        if (order.Length > 0) Build(0, order.Length, centers, 0);
        keys = [];
        (boxes, growing) = ([.. growing!], null);
        (corner, edge1, edge2) = (new Vector3[order.Length], new Vector3[order.Length], new Vector3[order.Length]);
        for (int i = 0; i < order.Length; i++)
        {
            var a = points[order[i] * 3];
            (corner[i], edge1[i], edge2[i]) = (a, points[order[i] * 3 + 1] - a, points[order[i] * 3 + 2] - a);
        }
    }

    public int Count => order.Length;

    private int Build(int first, int count, Vector3[] centers, int depth)
    {
        var boxes = growing!;
        int me = boxes.Count;
        Vector3 low = new(float.MaxValue), high = new(float.MinValue), near = low, far = high;
        for (int i = first; i < first + count; i++)
        {
            for (int k = 0; k < 3; k++)
            {
                low = Vector3.Min(low, points[order[i] * 3 + k]);
                high = Vector3.Max(high, points[order[i] * 3 + k]);
            }
            near = Vector3.Min(near, centers[order[i]]);
            far = Vector3.Max(far, centers[order[i]]);
        }
        boxes.Add(new Box { Low = low, High = high, First = first, Count = count });
        var size = far - near;
        int axis = size.X > size.Y && size.X > size.Z ? 0 : size.Y > size.Z ? 1 : 2;
        if (count <= Leaf || size[axis] <= 0 || depth >= Deepest - 2) return me;
        for (int i = first; i < first + count; i++) keys[i] = centers[order[i]][axis];
        Array.Sort(keys, order, first, count);
        int half = count / 2;
        Build(first, half, centers, depth + 1);
        int right = Build(first + half, count - half, centers, depth + 1);
        boxes[me] = boxes[me] with { Count = 0, Right = right, Axis = axis };
        return me;
    }

    /// <summary>Ближайшее попадание. way — единичной длины.</summary>
    public TreeHit Cast(Vector3 from, Vector3 way, float reach) => Walk(from, way, reach, any: false);

    /// <summary>Есть ли хоть что-нибудь на пути.</summary>
    public bool Blocked(Vector3 from, Vector3 way, float reach) => Walk(from, way, reach, any: true).Triangle >= 0;

    private TreeHit Walk(Vector3 from, Vector3 way, float reach, bool any)
    {
        var best = new TreeHit(reach, -1);
        if (boxes.Length == 0) return best;
        Span<int> stack = stackalloc int[Deepest * 2];
        int top = 0;
        stack[top++] = 0;
        static float Safe(float v) => MathF.Abs(v) < 1e-9f ? 1e-9f : v;
        var inverse = Vector3.One / new Vector3(Safe(way.X), Safe(way.Y), Safe(way.Z));
        while (top > 0)
        {
            int me = stack[--top];
            ref readonly var box = ref boxes[me];
            Vector3 a = (box.Low - from) * inverse, b = (box.High - from) * inverse, small = Vector3.Min(a, b), big = Vector3.Max(a, b);
            float enter = Math.Max(Math.Max(small.X, small.Y), small.Z), leave = Math.Min(Math.Min(big.X, big.Y), big.Z);
            if (leave < 0 || enter > leave || enter > best.Distance) continue;
            if (box.Count == 0)
            {
                // левая половина лежит сразу за родителем; первой (последней в стек) — та, куда летит луч
                bool backwards = (box.Axis == 0 ? way.X : box.Axis == 1 ? way.Y : way.Z) < 0;
                (stack[top], stack[top + 1]) = backwards ? (me + 1, box.Right) : (box.Right, me + 1);
                top += 2;
                continue;
            }
            for (int i = box.First; i < box.First + box.Count; i++)
                if (Hit(i, from, way) is var far && far > 1e-5f && far < best.Distance)
                {
                    best = new TreeHit(far, order[i]);
                    if (any) return best;
                }
        }
        return best;
    }

    /// <summary>Попадание в треугольник номер slot по порядку листьев (Мёллер — Трумбор).</summary>
    private float Hit(int slot, Vector3 from, Vector3 way)
    {
        Vector3 a = corner[slot], e = edge1[slot], f = edge2[slot];
        var p = Vector3.Cross(way, f);
        float det = Vector3.Dot(e, p);
        if (MathF.Abs(det) < 1e-12f) return -1;
        var t = from - a;
        float u = Vector3.Dot(t, p) / det;
        if (u < 0 || u > 1) return -1;
        var q = Vector3.Cross(t, e);
        float v = Vector3.Dot(way, q) / det;
        return v < 0 || u + v > 1 ? -1 : Vector3.Dot(f, q) / det;
    }
}
