using System.Numerics;

namespace PG.Simulation;

/// <summary>Контур тела отрезками: каждые две точки — одна линия. Координаты — от самого тела, без места и поворота.
/// Формы те же, что строит native/pg_physics.c: поправил там — поправь здесь, иначе гизмо соврёт.</summary>
public static unsafe class BodyLines
{
    private const int Steps = 32, MostTriangles = 100_000, MostHullLines = 256;

    /// <summary>У земли контура нет: он совпал бы с ней самой.</summary>
    public static List<Vector3> Of(BodySetup body)
    {
        var lines = new List<Vector3>();
        var size = Vector3.Max(Vector3.Abs(body.Size), new Vector3(.02f)) / 2;
        float radius = Math.Max(size.X, size.Z);
        switch (body.Shape)
        {
            case Shape.Land: break;
            case Shape.Sphere: Ball(lines, body.Center, Math.Max(radius, size.Y)); break;
            case Shape.Capsule when size.Y > radius + .001f: Pill(lines, body.Center, radius, size.Y - radius); break;
            case Shape.Cylinder: Barrel(lines, body.Center, size); break;
            case Shape.Mesh when body.Solid is { } solid && Model(lines, solid, body): break;
            default: Box(lines, body.Center, size); break;
        }
        return lines;
    }

    private static void Box(List<Vector3> lines, Vector3 center, Vector3 half)
    {
        Vector3 Corner(int i) => center + half * new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2 & 1) * 2 - 1);
        for (int a = 0; a < 8; a++)
            for (int bit = 1; bit < 8; bit <<= 1)
                if ((a & bit) == 0) lines.AddRange([Corner(a), Corner(a | bit)]);
    }

    /// <summary>Дуга от одной стороны к другой; turns = 1 — целый круг.</summary>
    private static void Arc(List<Vector3> lines, Vector3 center, Vector3 from, Vector3 to, float turns)
    {
        int steps = (int)(Steps * turns);
        Vector3 At(int i) => center + from * MathF.Cos(MathF.Tau * turns * i / steps) + to * MathF.Sin(MathF.Tau * turns * i / steps);
        for (int i = 0; i < steps; i++) lines.AddRange([At(i), At(i + 1)]);
    }

    private static void Ball(List<Vector3> lines, Vector3 center, float r)
    {
        Arc(lines, center, Vector3.UnitX * r, Vector3.UnitZ * r, 1);
        Arc(lines, center, Vector3.UnitX * r, Vector3.UnitY * r, 1);
        Arc(lines, center, Vector3.UnitZ * r, Vector3.UnitY * r, 1);
    }

    private static void Pill(List<Vector3> lines, Vector3 center, float r, float half)
    {
        foreach (float side in (float[])[1, -1])
        {
            var end = center + Vector3.UnitY * half * side;
            Arc(lines, end, Vector3.UnitX * r, Vector3.UnitZ * r, 1);
            Arc(lines, end, Vector3.UnitX * r, Vector3.UnitY * r * side, .5f);
            Arc(lines, end, Vector3.UnitZ * r, Vector3.UnitY * r * side, .5f);
        }
        Sides(lines, center, r, r, half);
    }

    private static void Barrel(List<Vector3> lines, Vector3 center, Vector3 half)
    {
        foreach (float side in (float[])[1, -1])
            Arc(lines, center + Vector3.UnitY * half.Y * side, Vector3.UnitX * half.X, Vector3.UnitZ * half.Z, 1);
        Sides(lines, center, half.X, half.Z, half.Y);
    }

    private static void Sides(List<Vector3> lines, Vector3 center, float x, float z, float half)
    {
        foreach (var way in (Vector3[])[new(x, 0, 0), new(-x, 0, 0), new(0, 0, z), new(0, 0, -z)])
            lines.AddRange([center + way + Vector3.UnitY * half, center + way - Vector3.UnitY * half]);
    }

    /// <summary>false — форма не получилась, физика возьмёт коробку.</summary>
    private static bool Model(List<Vector3> lines, SolidShape solid, BodySetup body)
    {
        if (solid.Points.Length < 3 || solid.Indices.Length < 3) return false;
        if (body.Motion != Motion.Static || body.Sensor) return Hull(lines, solid, body.SolidScale);
        var seen = new HashSet<(Vector3, Vector3)>();           // у соседних треугольников край общий
        int end = Math.Min(solid.Indices.Length / 3, MostTriangles) * 3;
        for (int i = 0; i < end; i++)
        {
            Vector3 a = solid.Points[solid.Indices[i]], b = solid.Points[solid.Indices[i % 3 == 2 ? i - 2 : i + 1]];
            if (!seen.Contains((b, a)) && seen.Add((a, b)))
                lines.AddRange([a * body.SolidScale, b * body.SolidScale]);
        }
        return true;
    }

    private static bool Hull(List<Vector3> lines, SolidShape solid, Vector3 scale)
    {
        Span<Vector3> found = stackalloc Vector3[MostHullLines * 2];
        int count;
        fixed (Vector3* points = solid.Points)
        fixed (Vector3* to = found)
        {
            nint hull = Native.pg_hull_create(points, solid.Points.Length);
            if (hull == 0) return false;
            count = Native.pg_hull_lines(hull, to, MostHullLines);
            Native.pg_hull_destroy(hull);
        }
        for (int i = 0; i < count * 2; i++) lines.Add(found[i] * scale);
        return true;
    }
}
