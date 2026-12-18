using System.Numerics;
using System.Runtime.CompilerServices;

namespace PG.Simulation;

/// <summary>
/// Выпуклые части модели для подвижного тела. Одна оболочка на всю модель закрывает впадины: чашка без дырки,
/// буква «П» как кирпич. Поэтому модель делится: сначала на отдельные куски (у стула — ножки и сиденье),
/// потом вогнутый кусок пополам по длинной стороне, пока его оболочка не станет близка к нему самому.
/// </summary>
public static unsafe class ConvexParts
{
    /// <summary>Во столько раз оболочка может быть больше куска, и он ещё считается выпуклым.</summary>
    public const float Concave = 1.2f;

    public const int MostParts = 24, Deepest = 4, FewestTriangles = 8;

    private static readonly ConditionalWeakTable<SolidShape, Vector3[][]> known = [];

    /// <summary>Точки каждой части. Одна модель считается один раз.</summary>
    public static Vector3[][] Of(SolidShape shape) => known.GetValue(shape, Split);

    /// <summary>Части для физики (pg_parts); 0 — ни одна не вышла: модель плоская.</summary>
    public static nint Make(Vector3[][] parts)
    {
        var points = parts.SelectMany(part => part).ToArray();
        var starts = new int[parts.Length + 1];
        for (int i = 0; i < parts.Length; i++) starts[i + 1] = starts[i] + parts[i].Length;
        if (points.Length < 4) return 0;
        fixed (Vector3* first = points)
        fixed (int* start = starts)
            return Native.pg_parts_create(first, start, parts.Length);
    }

    private static Vector3[][] Split(SolidShape shape)
    {
        var triangles = Triangles(shape);
        var pieces = Pieces(shape, triangles);
        if (pieces.Count > MostParts) pieces = [triangles];             // мелочи слишком много: делим целое по сторонам
        var queue = new PriorityQueue<(List<int> Triangles, int Depth), float>();
        foreach (var piece in pieces) queue.Enqueue((piece, 0), 0);
        var done = new List<Vector3[]>();
        while (queue.TryDequeue(out var piece, out _))
        {
            var points = PointsOf(shape, piece.Triangles);
            bool last = done.Count + queue.Count + 2 > MostParts || piece.Depth >= Deepest || piece.Triangles.Count < FewestTriangles;
            if (last || Convex(shape, piece.Triangles, points) || Halves(shape, piece.Triangles) is not var (left, right))
            {
                done.Add(points);
                continue;
            }
            queue.Enqueue((left, piece.Depth + 1), piece.Depth + 1);
            queue.Enqueue((right, piece.Depth + 1), piece.Depth + 1);
        }
        return [.. done];
    }

    private static List<int> Triangles(SolidShape shape) => [.. Enumerable.Range(0, shape.Indices.Length / 3)];

    /// <summary>Отдельные куски: треугольники, связанные общими точками. Одинаковые точки на шве склеиваются.</summary>
    private static List<List<int>> Pieces(SolidShape shape, List<int> triangles)
    {
        var welded = new Dictionary<(int, int, int), int>();
        var root = new int[shape.Points.Length];
        for (int i = 0; i < root.Length; i++)
        {
            var point = shape.Points[i];
            var key = ((int)MathF.Round(point.X * 10000), (int)MathF.Round(point.Y * 10000), (int)MathF.Round(point.Z * 10000));
            root[i] = welded.TryGetValue(key, out int same) ? same : welded[key] = i;
        }
        var parent = Enumerable.Range(0, root.Length).ToArray();
        int Find(int point)
        {
            while (parent[point] != point) point = parent[point] = parent[parent[point]];
            return point;
        }
        foreach (int triangle in triangles)
        {
            int first = Find(root[shape.Indices[triangle * 3]]);
            for (int corner = 1; corner < 3; corner++) parent[Find(root[shape.Indices[triangle * 3 + corner]])] = first;
        }
        return [.. triangles.GroupBy(triangle => Find(root[shape.Indices[triangle * 3]])).Select(group => group.ToList())];
    }

    private static Vector3[] PointsOf(SolidShape shape, List<int> triangles) =>
        [.. triangles.SelectMany(triangle => (int[])[shape.Indices[triangle * 3], shape.Indices[triangle * 3 + 1], shape.Indices[triangle * 3 + 2]]).Distinct().Select(index => shape.Points[index])];

    /// <summary>Оболочка не сильно больше самого куска. Объём куска — по его граням от середины (у открытого куска — примерно).</summary>
    private static bool Convex(SolidShape shape, List<int> triangles, Vector3[] points)
    {
        float hull;
        fixed (Vector3* first = points) hull = Native.pg_hull_volume(first, points.Length);
        if (hull <= 1e-9f) return true;
        var middle = points.Aggregate(Vector3.Zero, (sum, point) => sum + point) / points.Length;
        float own = 0;
        foreach (int triangle in triangles)
        {
            Vector3 a = shape.Points[shape.Indices[triangle * 3]] - middle;
            Vector3 b = shape.Points[shape.Indices[triangle * 3 + 1]] - middle;
            Vector3 c = shape.Points[shape.Indices[triangle * 3 + 2]] - middle;
            own += Vector3.Dot(a, Vector3.Cross(b, c)) / 6;
        }
        return hull <= MathF.Abs(own) * Concave;
    }

    /// <summary>Пополам по самой длинной стороне коробки куска; null — одна половина пустая.</summary>
    private static (List<int>, List<int>)? Halves(SolidShape shape, List<int> triangles)
    {
        Vector3 Center(int triangle) => (shape.Points[shape.Indices[triangle * 3]] + shape.Points[shape.Indices[triangle * 3 + 1]] + shape.Points[shape.Indices[triangle * 3 + 2]]) / 3;
        var centers = triangles.Select(Center).ToList();
        var low = centers.Aggregate(Vector3.Min);
        var high = centers.Aggregate(Vector3.Max);
        var size = high - low;
        int axis = size.X >= size.Y && size.X >= size.Z ? 0 : size.Y >= size.Z ? 1 : 2;
        float cut = (low[axis] + high[axis]) / 2;
        var left = new List<int>();
        var right = new List<int>();
        for (int i = 0; i < triangles.Count; i++) (centers[i][axis] < cut ? left : right).Add(triangles[i]);
        return left.Count == 0 || right.Count == 0 ? null : (left, right);
    }
}
