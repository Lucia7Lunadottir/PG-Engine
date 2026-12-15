using System.Numerics;

namespace PG.EditorHost.SceneTools;

/// <summary>
/// Ручка инструмента на экране: стрелка оси, квадрат плоскости или крестик в середине. Lines — отрезки (точки картинки),
/// Square — четыре угла квадрата (у остальных null), Tip — кружок на конце стрелки.
/// </summary>
public sealed record ScreenHandle(string Name, Vector4 Color, IReadOnlyList<(Vector2 A, Vector2 B)> Lines, bool Tip, Vector2[]? Square = null)
{
    /// <summary>Сколько точек экрана от мыши до ручки: внутри квадрата — 0.</summary>
    public float Distance(Vector2 at)
    {
        if (Square is { } corners) return Inside(corners, at) ? 0 : float.MaxValue;
        float best = float.MaxValue;
        foreach (var (a, b) in Lines) best = Math.Min(best, ToSegment(at, a, b));
        return best;
    }

    private static float ToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        var d = b - a;
        float length2 = Vector2.Dot(d, d);
        float t = length2 > 0 ? Math.Clamp(Vector2.Dot(p - a, d) / length2, 0, 1) : 0;
        return Vector2.Distance(p, a + d * t);
    }

    /// <summary>Внутри ли точка многоугольника (правило чётности, как у Qt OddEvenFill).</summary>
    private static bool Inside(Vector2[] corners, Vector2 p)
    {
        bool inside = false;
        for (int i = 0, j = corners.Length - 1; i < corners.Length; j = i++)
        {
            var (a, b) = (corners[i], corners[j]);
            bool crosses = (a.Y > p.Y) != (b.Y > p.Y) && p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X;
            if (crosses) inside = !inside;
        }
        return inside;
    }
}
