using System.Numerics;

namespace PG.Navigation;

/// <summary>Из чего сделан мир: треугольники пола и стен. По ним считается, где можно ходить.</summary>
public sealed class NavGeometry
{
    private readonly List<float> points = [];
    private readonly List<int> triangles = [];

    public float[] Points => [.. points];
    public int[] Triangles => [.. triangles];
    public bool Empty => triangles.Count == 0;

    private static readonly int[] BoxFaces = [0, 1, 3, 0, 3, 2, 4, 6, 7, 4, 7, 5, 0, 4, 5, 0, 5, 1, 2, 3, 7, 2, 7, 6, 0, 2, 6, 0, 6, 4, 1, 5, 7, 1, 7, 3];

    /// <summary>place — куда ставит точки.</summary>
    public void Add(IReadOnlyList<Vector3> shape, IReadOnlyList<int> indices, Func<Vector3, Vector3> place)
    {
        int first = points.Count / 3;
        foreach (var p in shape)
        {
            var at = place(p);
            points.Add(at.X);
            points.Add(at.Y);
            points.Add(at.Z);
        }
        foreach (int i in indices) triangles.Add(first + i);
    }

    public void AddBox(Vector3 size, Func<Vector3, Vector3> place)
    {
        var corners = new Vector3[8];
        for (int i = 0; i < 8; i++)
            corners[i] = new Vector3((i & 4) == 0 ? -.5f : .5f, (i & 2) == 0 ? -.5f : .5f, (i & 1) == 0 ? -.5f : .5f) * size;
        Add(corners, BoxFaces, place);
    }

    /// <summary>Столб: капсула и цилиндр.</summary>
    public void AddColumn(Vector3 size, Func<Vector3, Vector3> place)
    {
        const int Sides = 12;
        var ring = new List<Vector3>();
        var faces = new List<int>();
        for (int i = 0; i < Sides; i++)
        {
            var (sin, cos) = MathF.SinCos(i * MathF.Tau / Sides);
            ring.Add(new Vector3(cos * size.X / 2, -size.Y / 2, sin * size.Z / 2));
            ring.Add(new Vector3(cos * size.X / 2, size.Y / 2, sin * size.Z / 2));
            int a = i * 2, b = (i + 1) % Sides * 2;
            faces.AddRange([a, a + 1, b + 1, a, b + 1, b]);
            if (i is > 0 and < Sides - 1) faces.AddRange([1, b + 1, a + 1, 0, a, b]);
        }
        Add(ring, faces, place);
    }

    /// <summary>Земля: сетка высот, строка за строкой вдоль X.</summary>
    public void AddLand(float[] heights, Vector3 size, Func<Vector3, Vector3> place)
    {
        int side = (int)MathF.Sqrt(heights.Length);
        if (side < 2) return;
        var shape = new Vector3[side * side];
        var faces = new List<int>((side - 1) * (side - 1) * 6);
        for (int z = 0; z < side; z++)
            for (int x = 0; x < side; x++)
            {
                shape[z * side + x] = new Vector3(x * size.X / (side - 1), heights[z * side + x], z * size.Z / (side - 1));
                if (x + 1 >= side || z + 1 >= side) continue;
                int a = z * side + x;
                faces.AddRange([a, a + side, a + 1, a + 1, a + side, a + side + 1]);
            }
        Add(shape, faces, place);
    }
}
