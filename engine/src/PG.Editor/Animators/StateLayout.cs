using System.Numerics;
using PG.UIElements;

namespace PG.Editor.Animators;

/// <summary>Размеры плашки состояния и геометрия стрелок на поле «Аниматора». Те же числа — в app/animator_shown.py.</summary>
public static class StateLayout
{
    public const float Width = 180;
    public const float Height = 42;
    /// <summary>На сколько стрелка сдвинута вбок от линии между серединами: встречные стрелки не сливаются.</summary>
    public const float Side = 7;
    /// <summary>Как близко к стрелке надо щёлкнуть.</summary>
    public const float Reach = 7;
    /// <summary>Мельче этого надписи не прочитать: «показать всё» мельче не делает.</summary>
    public const float MinZoom = .6f;

    public static Rect Box(Vector2 at) => new(at.X, at.Y, Width, Height);

    public static Vector2 Middle(Vector2 at) => at + new Vector2(Width / 2, Height / 2);

    /// <summary>Концы стрелки между плашками, стоящими в точках from и to: от середины к середине, со сдвигом вбок.</summary>
    public static (Vector2 A, Vector2 B) Arrow(Vector2 from, Vector2 to)
    {
        var a = Middle(from);
        var b = Middle(to);
        var way = b - a;
        float length = way.Length();
        var side = length > 1 ? new Vector2(-way.Y, way.X) / length * Side : new Vector2(0, -Height);
        return (a + side, b + side);
    }

    /// <summary>Расстояние от точки до отрезка.</summary>
    public static float Away(Vector2 p, Vector2 a, Vector2 b)
    {
        var along = b - a;
        float length = along.LengthSquared();
        float t = length < 1e-6f ? 0 : Math.Clamp(Vector2.Dot(p - a, along) / length, 0, 1);
        return Vector2.Distance(p, a + along * t);
    }
}
