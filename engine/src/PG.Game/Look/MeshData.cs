using System.Numerics;
using PG.Core.Meshes;

namespace PG;

/// <summary>
/// Меш из кода: вершины и треугольники — для процедурного мира (земля, пещеры, дороги, здания по правилам).
/// <code>
/// var mesh = new MeshData();
/// mesh.SetVertices([new(0, 0, 0), new(0, 0, 1), new(1, 0, 1), new(1, 0, 0)]);
/// mesh.SetTriangles([0, 2, 1, 0, 3, 2]);       // по три номера вершин на треугольник; сверху — по часовой стрелке
/// mesh.RecalculateNormals();                   // или свои: mesh.SetNormals(…)
/// self.MeshRenderer.SetMesh(mesh);             // объект рисует этот меш; Collider с Shape = Mesh — по нему же ходят
/// </code>
/// Лицевая сторона треугольника — та, с которой его вершины идут по часовой стрелке. Меш не видно или луч проходит
/// насквозь — он вывернут: <see cref="FlipTriangles"/>. Материал — обычный, из MeshRenderer.
/// Менять меш можно сколько угодно: поправила вершины — снова <c>SetMesh</c>.
/// </summary>
public sealed class MeshData
{
    private Vector3[] vertices = [];
    private Vector3[] normals = [];
    private Vector2[] uvs = [];
    private int[] triangles = [];

    public int VertexCount => vertices.Length;

    public int TriangleCount => triangles.Length / 3;

    /// <summary>Вершины в координатах объекта.</summary>
    public void SetVertices(IEnumerable<Vector3> points) => vertices = [.. points];

    /// <summary>Треугольники: по три номера вершин.</summary>
    public void SetTriangles(IEnumerable<int> indices)
    {
        int[] taken = [.. indices];
        if (taken.Length % 3 != 0)
            throw new ArgumentException($"номеров вершин {taken.Length}: должно делиться на три — по три на треугольник", nameof(indices));
        triangles = taken;
    }

    /// <summary>Вывернуть меш: лицевой станет другая сторона каждого треугольника. Нормали после этого посчитай заново.</summary>
    public void FlipTriangles()
    {
        for (int i = 0; i + 2 < triangles.Length; i += 3)
            (triangles[i + 1], triangles[i + 2]) = (triangles[i + 2], triangles[i + 1]);
        normals = [];
    }

    /// <summary>Нормали — по одной на вершину. Не задала — посчитай <see cref="RecalculateNormals"/>.</summary>
    public void SetNormals(IEnumerable<Vector3> directions) => normals = [.. directions];

    /// <summary>Координаты картинки — по одной паре на вершину (0…1). Не задала — картинка материала не ляжет, цвет будет.</summary>
    public void SetUVs(IEnumerable<Vector2> coordinates) => uvs = [.. coordinates];

    /// <summary>Посчитать нормали по треугольникам: вершина смотрит туда, куда в среднем смотрят её треугольники (гладко).</summary>
    public void RecalculateNormals()
    {
        Check();
        var sum = new Vector3[vertices.Length];
        for (int i = 0; i < triangles.Length; i += 3)
        {
            int a = triangles[i];
            int b = triangles[i + 1];
            int c = triangles[i + 2];
            var face = Vector3.Cross(vertices[c] - vertices[a], vertices[b] - vertices[a]);     // лицо — по часовой стрелке
            sum[a] += face;
            sum[b] += face;
            sum[c] += face;
        }
        normals = [.. sum.Select(n => n.LengthSquared() > 1e-12f ? Vector3.Normalize(n) : Vector3.UnitY)];
    }

    /// <summary>Готовый меш для движка. Ошибку в данных (номер вершины за краем, не то число нормалей) называет словами.</summary>
    internal RuntimeMesh Build()
    {
        Check();
        if (normals.Length != vertices.Length) RecalculateNormals();
        if (uvs.Length != 0 && uvs.Length != vertices.Length)
            throw new InvalidOperationException($"координат картинки {uvs.Length}, а вершин {vertices.Length}: нужно по одной на вершину");
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        foreach (var point in vertices)
        {
            min = Vector3.Min(min, point);
            max = Vector3.Max(max, point);
        }
        if (vertices.Length == 0) (min, max) = (Vector3.Zero, Vector3.Zero);
        var coordinates = uvs.Length == vertices.Length ? uvs : new Vector2[vertices.Length];
        return new RuntimeMesh([.. vertices], [.. normals], [.. coordinates], [.. triangles], min, max);
    }

    private void Check()
    {
        int bad = Array.FindIndex(triangles, n => n < 0 || n >= vertices.Length);
        if (bad >= 0)
            throw new InvalidOperationException($"треугольник {bad / 3} ссылается на вершину {triangles[bad]}, а вершин всего {vertices.Length}");
        if (normals.Length != 0 && normals.Length != vertices.Length)
            throw new InvalidOperationException($"нормалей {normals.Length}, а вершин {vertices.Length}: нужно по одной на вершину");
    }
}
