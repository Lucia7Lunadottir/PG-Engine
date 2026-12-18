using System.Numerics;

namespace PG;

/// <summary>Куда попал луч 2D: точка и сторона поверхности в плоскости XY.</summary>
public readonly struct RayHit2D(ObjectLink found, Vector2 point, Vector2 normal, float distance)
{
    /// <summary>В кого попал.</summary>
    public ObjectLink Object => found;

    public Vector2 Point => point;

    /// <summary>Куда смотрит поверхность.</summary>
    public Vector2 Normal => normal;

    /// <summary>Сколько метров пролетел.</summary>
    public float Distance => distance;
}

/// <summary>
/// Физика 2D из кода: лучи и проверки в плоскости игры (Z = 0). Замечает Collider2D, плитки с Collision и обычные
/// Collider, которые пересекают эту плоскость. Зоны (IsTrigger) луч не замечает.
/// <code>
/// if (Physics2D.Raycast(position, Vector2.down, out var hit, 1.1f, Self)) { /* под ногами земля */ }
/// foreach (var enemy in Physics2D.OverlapCircle(position, 3, Layers.Enemy)) { … }
/// </code>
/// </summary>
public static class Physics2D
{
    /// <summary>Пустить луч в плоскости. ignore — кого не замечать: обычно себя.</summary>
    public static bool Raycast(Vector2 from, Vector2 direction, out RayHit2D hit, float distance = 1000, ObjectLink ignore = default) =>
        Flat(Physics.Raycast(Deep(from), Deep(direction), out var found, distance, ignore), found, out hit);

    /// <summary>Луч, который замечает только эти слои.</summary>
    public static bool Raycast(Vector2 from, Vector2 direction, out RayHit2D hit, float distance, ObjectLink ignore, params ReadOnlySpan<Layer> layers) =>
        Flat(Physics.Raycast(Deep(from), Deep(direction), out var found, distance, ignore, layers), found, out hit);

    /// <summary>Есть ли что-то на пути луча.</summary>
    public static bool Raycast(Vector2 from, Vector2 direction, float distance = 1000, ObjectLink ignore = default) =>
        Physics.Raycast(Deep(from), Deep(direction), distance, ignore);

    /// <summary>Толстый луч: круг радиусом radius летит по направлению. Для «пролезу ли я тут».</summary>
    public static bool CircleCast(Vector2 from, float radius, Vector2 direction, out RayHit2D hit, float distance = 1000, ObjectLink ignore = default) =>
        Flat(Physics.SphereCast(Deep(from), radius, Deep(direction), out var found, distance, ignore), found, out hit);

    /// <summary>Кто внутри круга.</summary>
    public static IReadOnlyList<ObjectLink> OverlapCircle(Vector2 center, float radius) => Physics.OverlapSphere(Deep(center), radius);

    /// <summary>Кто из этих слоёв внутри круга.</summary>
    public static IReadOnlyList<ObjectLink> OverlapCircle(Vector2 center, float radius, params ReadOnlySpan<Layer> layers) =>
        Physics.OverlapSphere(Deep(center), radius, layers);

    /// <summary>Кто под этой точкой: щелчок мышью по объекту 2D.</summary>
    public static IReadOnlyList<ObjectLink> OverlapPoint(Vector2 point) => Physics.OverlapSphere(Deep(point), .001f);

    private static Vector3 Deep(Vector2 flat) => new(flat, 0);

    private static bool Flat(bool hit, in RayHit found, out RayHit2D flat)
    {
        flat = hit ? new RayHit2D(found.Object, new Vector2(found.Point.X, found.Point.Y), Normalized(found.Normal), found.Distance) : default;
        return hit;
    }

    private static Vector2 Normalized(Vector3 normal)
    {
        var flat = new Vector2(normal.X, normal.Y);
        return flat.LengthSquared() > 1e-8f ? Vector2.Normalize(flat) : flat;
    }
}
