using System.Numerics;

namespace PG;

/// <summary>
/// Круг на земле (по осям X и Z, вокруг вертикали): где точка на круге и на каком она угле.
/// Угол в градусах: 0 — вдоль +X, 90 — вдоль −Z («вперёд» у объектов), растёт против часовой стрелки, если смотреть сверху.
/// <c>transform.Position = Circle.Point(center, 5, angle);</c> — встать на круг радиусом 5 метров.
/// </summary>
public static class Circle
{
    /// <summary>Точка на круге: центр, радиус в метрах, угол в градусах. Высота — как у центра.</summary>
    public static Vector3 Point(Vector3 center, float radius, float degrees)
    {
        float radians = degrees * MathF.PI / 180;
        return center + new Vector3(MathF.Cos(radians), 0, -MathF.Sin(radians)) * radius;
    }

    /// <summary>На каком угле круга стоит точка (в градусах, от 0 до 360). Высота не важна.</summary>
    public static float Angle(Vector3 center, Vector3 point)
    {
        var way = point - center;
        float degrees = MathF.Atan2(-way.Z, way.X) * 180 / MathF.PI;
        return degrees < 0 ? degrees + 360 : degrees;
    }

    /// <summary>Куда смотреть, идя по кругу в этом угле: по касательной. clockwise — по часовой стрелке (сверху).</summary>
    public static Vector3 Direction(float degrees, bool clockwise)
    {
        float radians = degrees * MathF.PI / 180;
        var along = new Vector3(-MathF.Sin(radians), 0, -MathF.Cos(radians));
        return clockwise ? -along : along;
    }

    /// <summary>На сколько градусов повернуть, чтобы пройти по кругу radius столько метров.</summary>
    public static float DegreesFor(float metres, float radius) => radius > 1e-4f ? metres / radius * 180 / MathF.PI : 0;
}
