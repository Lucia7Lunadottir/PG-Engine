using System.Numerics;

namespace PG.Simulation;

/// <summary>Треугольники модели: по ним делается Collider с Shape = Mesh. Одна модель — один такой объект на всех.</summary>
public sealed record SolidShape(Vector3[] Points, int[] Indices);

/// <summary>
/// Формы моделей, готовые для физики. Неподвижное тело — точная форма, треугольник к треугольнику.
/// Подвижное — выпуклые части (ConvexParts): так быстро и не проваливается, а впадины и ручки остаются.
/// </summary>
internal sealed unsafe class Solids
{
    private readonly Dictionary<(SolidShape, bool Exact), nint> made = new(Same.Instance);

    /// <summary>0 — сделать не вышло: модель плоская или пустая.</summary>
    public nint Get(SolidShape shape, bool exact)
    {
        if (made.TryGetValue((shape, exact), out nint known)) return known;
        nint result = 0;
        if (shape.Points.Length >= 3 && shape.Indices.Length >= 3)
            fixed (Vector3* points = shape.Points)
            fixed (int* indices = shape.Indices)
                result = exact ? Native.pg_mesh_create(points, shape.Points.Length, indices, shape.Indices.Length / 3) : ConvexParts.Make(ConvexParts.Of(shape));
        return made[(shape, exact)] = result;
    }

    /// <summary>Только когда физического мира уже нет: тела этими формами пользуются.</summary>
    public void Free()
    {
        foreach (var ((_, exact), solid) in made)
        {
            if (solid == 0) continue;
            if (exact) Native.pg_mesh_destroy(solid);
            else Native.pg_parts_destroy(solid);
        }
        made.Clear();
    }

    /// <summary>Сравнивать миллионы точек незачем: у модели форма одна.</summary>
    private sealed class Same : IEqualityComparer<(SolidShape Shape, bool Exact)>
    {
        public static readonly Same Instance = new();

        public bool Equals((SolidShape Shape, bool Exact) a, (SolidShape Shape, bool Exact) b) => ReferenceEquals(a.Shape, b.Shape) && a.Exact == b.Exact;

        public int GetHashCode((SolidShape Shape, bool Exact) key) => HashCode.Combine(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(key.Shape), key.Exact);
    }
}
