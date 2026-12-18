using System.Numerics;

namespace PG.Core.Meshes;

/// <summary>
/// Поверхность, на которую ложится декаль: треугольники модели и где модель стоит в мире. Лицевая сторона треугольника — та,
/// откуда его вершины идут по часовой стрелке (как у всех сеток движка); зеркальный World переворачивает её.
/// </summary>
public readonly record struct DecalReceiver(Vector3[] Points, int[] Indices, Matrix4x4 World);

/// <summary>
/// Декаль сеткой: из треугольников под коробкой декали вырезается кусок, на нём — развёртка картинки сверху вниз.
/// Считается один раз (и когда декаль или то, что под ней, сдвинули); рисуется обычным материалом — со светом, тенями и туманом,
/// без лишней работы в кадре.
/// <para>
/// Коробка — куб от −0.5 до 0.5, поставленный в мир матрицей box. Картинка проецируется вниз, вдоль −Y коробки: X картинки —
/// вдоль X коробки, верх картинки — к её −Z.
/// </para>
/// </summary>
public static class DecalCutter
{
    /// <summary>Самое большое число треугольников одной декали: дальше обрезаем, а не вешаем кадр.</summary>
    public const int MostTriangles = 20000;

    /// <param name="box">Коробка декали в мире (с её размером).</param>
    /// <param name="receivers">Поверхности под ней.</param>
    /// <param name="angleLimit">Круче этого угла к направлению декали (в градусах) поверхность не красится: стены у пола.</param>
    /// <param name="lift">На сколько метров приподнять над поверхностью, чтобы не мерцала с ней.</param>
    public static RuntimeMesh? Cut(Matrix4x4 box, IEnumerable<DecalReceiver> receivers, float angleLimit = 70, float lift = .004f)
    {
        if (!Matrix4x4.Invert(box, out var toBox)) return null;
        var up = Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitY, box));
        float steepest = MathF.Cos(Math.Clamp(angleLimit, 0, 90) * MathF.PI / 180);
        var positions = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        var indices = new List<int>();
        var polygon = new List<Vector3>(9);
        var spare = new List<Vector3>(9);
        foreach (var receiver in receivers)
        {
            var world = Array.ConvertAll(receiver.Points, point => Vector3.Transform(point, receiver.World));
            var local = Array.ConvertAll(world, point => Vector3.Transform(point, toBox));
            var all = receiver.Indices;
            bool mirrored = receiver.World.GetDeterminant() < 0;
            for (int i = 0; i + 2 < all.Length; i += 3)
            {
                int a = all[i], b = all[i + 1], c = all[i + 2];
                if (Outside(local[a], local[b], local[c])) continue;
                var cross = mirrored ? Vector3.Cross(world[b] - world[a], world[c] - world[a]) : Vector3.Cross(world[c] - world[a], world[b] - world[a]);
                if (cross.LengthSquared() < 1e-12f) continue;
                var normal = Vector3.Normalize(cross);
                if (Vector3.Dot(normal, up) < Math.Max(steepest, 1e-3f)) continue;        // смотрит вбок, вниз или это изнанка
                polygon.Clear();
                polygon.Add(local[a]);
                polygon.Add(local[b]);
                polygon.Add(local[c]);
                Clip(polygon, spare);
                if (polygon.Count < 3) continue;
                if (indices.Count / 3 + polygon.Count - 2 > MostTriangles) return Finish(positions, normals, uvs, indices);
                int first = positions.Count;
                foreach (var point in polygon)
                {
                    positions.Add(Vector3.Transform(point, box) + normal * lift);
                    normals.Add(normal);
                    uvs.Add(new Vector2(point.X + .5f, point.Z + .5f));
                }
                for (int k = 1; k + 1 < polygon.Count; k++)
                {
                    indices.Add(first);
                    indices.Add(first + k);
                    indices.Add(first + k + 1);
                }
            }
        }
        return Finish(positions, normals, uvs, indices);
    }

    private static RuntimeMesh? Finish(List<Vector3> positions, List<Vector3> normals, List<Vector2> uvs, List<int> indices)
    {
        if (indices.Count == 0) return null;
        Vector3 min = positions[0], max = positions[0];
        foreach (var point in positions)
        {
            min = Vector3.Min(min, point);
            max = Vector3.Max(max, point);
        }
        return new RuntimeMesh([.. positions], [.. normals], [.. uvs], [.. indices], min, max);
    }

    /// <summary>Весь треугольник по одну сторону какой-нибудь стенки коробки.</summary>
    private static bool Outside(Vector3 a, Vector3 b, Vector3 c) =>
        a.X > .5f && b.X > .5f && c.X > .5f || a.X < -.5f && b.X < -.5f && c.X < -.5f
        || a.Y > .5f && b.Y > .5f && c.Y > .5f || a.Y < -.5f && b.Y < -.5f && c.Y < -.5f
        || a.Z > .5f && b.Z > .5f && c.Z > .5f || a.Z < -.5f && b.Z < -.5f && c.Z < -.5f;

    /// <summary>Обрезать многоугольник шестью стенками коробки (Сазерленд — Ходжмен).</summary>
    private static void Clip(List<Vector3> polygon, List<Vector3> spare)
    {
        for (int axis = 0; axis < 3 && polygon.Count >= 3; axis++)
        {
            ClipBy(polygon, spare, axis, 1);
            ClipBy(polygon, spare, axis, -1);
        }
    }

    /// <summary>Оставить часть, где side · point[axis] ≤ 0.5.</summary>
    private static void ClipBy(List<Vector3> polygon, List<Vector3> spare, int axis, float side)
    {
        if (polygon.Count < 3) return;
        spare.Clear();
        for (int i = 0; i < polygon.Count; i++)
        {
            var now = polygon[i];
            var next = polygon[(i + 1) % polygon.Count];
            float nowDistance = .5f - side * now[axis];
            float nextDistance = .5f - side * next[axis];
            if (nowDistance >= 0) spare.Add(now);
            if (nowDistance >= 0 != nextDistance >= 0)
                spare.Add(Vector3.Lerp(now, next, nowDistance / (nowDistance - nextDistance)));
        }
        polygon.Clear();
        polygon.AddRange(spare);
    }
}
