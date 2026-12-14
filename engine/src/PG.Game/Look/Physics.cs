using System.Numerics;
using Friflo.Engine.ECS;

namespace PG;

/// <summary>Скорость тела, которое двигает физика. Поменяй её — тело полетит иначе. Метры в секунду.</summary>
public struct Velocity : IComponent
{
    public Vector3 Linear;
}

/// <summary>
/// Объекта только что коснулись. Висит на нём ровно один кадр. Удобнее метод OnTriggerEnter внутри компонента.
/// </summary>
public struct Touched : IComponent
{
    /// <summary>Кто коснулся.</summary>
    public Entity Other;

    /// <summary>Касание зоны (IsTrigger), а не удар.</summary>
    public bool Trigger;
}

/// <summary>Касание: параметр методов OnTriggerEnter, OnCollisionEnter и похожих.</summary>
public readonly struct Contact(ObjectLink other, Vector3 point = default, Vector3 normal = default, float speed = 0)
{
    /// <summary>Кого коснулись.</summary>
    public ObjectLink Other => other;

    /// <summary>Где ударились: сюда ставят искры. У зоны — где был тот, кто вошёл. Пока касаются, это место первого удара.</summary>
    public Vector3 Point => point;

    /// <summary>Куда смотрит поверхность, о которую ударились: в мою сторону. У зоны — ноль.</summary>
    public Vector3 Normal => normal;

    /// <summary>С какой скоростью ударились, метров в секунду.</summary>
    public float Speed => speed;
}

/// <summary>Куда попал луч.</summary>
public readonly struct RayHit(ObjectLink found, Vector3 point, Vector3 normal, float distance)
{
    /// <summary>В кого попал.</summary>
    public ObjectLink Object => found;

    public Vector3 Point => point;

    /// <summary>Куда смотрит поверхность.</summary>
    public Vector3 Normal => normal;

    /// <summary>Сколько метров пролетел.</summary>
    public float Distance => distance;
}

/// <summary>Физика из кода игры: <c>if (Physics.Raycast(from, direction, out var hit, 10)) …</c>. Зоны (IsTrigger) луч не замечает.</summary>
public static class Physics
{
    /// <summary>Пустить луч. ignore — кого не замечать: обычно себя.</summary>
    public static bool Raycast(Vector3 from, Vector3 direction, out RayHit hit, float distance = 1000, ObjectLink ignore = default) =>
        SphereCast(from, 0, direction, out hit, distance, ignore);

    /// <summary>Луч, который замечает только эти слои: <c>Physics.Raycast(from, way, out var hit, 10, Layers.Enemy, Layers.Wall)</c>.</summary>
    public static bool Raycast(Vector3 from, Vector3 direction, out RayHit hit, float distance, params ReadOnlySpan<Layer> layers) =>
        Cast(from, 0, direction, out hit, distance, default, Bits(layers));

    /// <summary>То же, не замечая себя.</summary>
    public static bool Raycast(Vector3 from, Vector3 direction, out RayHit hit, float distance, ObjectLink ignore, params ReadOnlySpan<Layer> layers) =>
        Cast(from, 0, direction, out hit, distance, ignore, Bits(layers));

    /// <summary>Есть ли что-нибудь на пути.</summary>
    public static bool Raycast(Vector3 from, Vector3 direction, float distance = 1000, ObjectLink ignore = default) =>
        Raycast(from, direction, out _, distance, ignore);

    /// <summary>Толстый луч: катим шар.</summary>
    public static bool SphereCast(Vector3 from, float radius, Vector3 direction, out RayHit hit, float distance = 1000, ObjectLink ignore = default) =>
        Cast(from, radius, direction, out hit, distance, ignore, ulong.MaxValue);

    /// <summary>Толстый луч, который замечает только эти слои.</summary>
    public static bool SphereCast(Vector3 from, float radius, Vector3 direction, out RayHit hit, float distance, ObjectLink ignore, params ReadOnlySpan<Layer> layers) =>
        Cast(from, radius, direction, out hit, distance, ignore, Bits(layers));

    private static ulong Bits(ReadOnlySpan<Layer> layers) => World.Current?.Layers.Any(layers) ?? 0;

    private static bool Cast(Vector3 from, float radius, Vector3 direction, out RayHit hit, float distance, ObjectLink ignore, ulong layers)
    {
        hit = default;
        if (World.Current?.Physics is not { } physics || direction.LengthSquared() < 1e-12f || !(distance > 0))
            return false;
        if (physics.Sweep(ignore.Entity, from, Vector3.Normalize(direction) * distance, Math.Max(0, radius), layers) is not { } found)
            return false;
        hit = new RayHit(new ObjectLink(found.Entity), found.Point, found.Normal, found.Fraction * distance);
        return true;
    }

    /// <summary>Кто есть внутри шара: взрыв, радиус атаки.</summary>
    public static IReadOnlyList<ObjectLink> OverlapSphere(Vector3 center, float radius) => Overlap(center, radius, ulong.MaxValue);

    /// <summary>Кто из этих слоёв внутри шара.</summary>
    public static IReadOnlyList<ObjectLink> OverlapSphere(Vector3 center, float radius, params ReadOnlySpan<Layer> layers) => Overlap(center, radius, Bits(layers));

    private static IReadOnlyList<ObjectLink> Overlap(Vector3 center, float radius, ulong layers) =>
        World.Current?.Physics is { } physics && radius > 0 ? physics.Inside(center, radius, layers).Select(e => new ObjectLink(e)).ToList() : [];

    /// <summary>Есть ли кто-нибудь внутри шара.</summary>
    public static bool CheckSphere(Vector3 center, float radius) => OverlapSphere(center, radius).Count > 0;
}

/// <summary>Во что упёрся шар. Fraction — какую долю пути он прошёл.</summary>
public readonly record struct SweepHit(Vector3 Point, Vector3 Normal, float Fraction, Entity Entity);

/// <summary>Капсула персонажа: на какой высоте над его точкой середины её концов.</summary>
public readonly record struct Capsule(float Bottom, float Top, float Radius);

public enum ContactKind { Enter, Stay, Exit }

/// <summary>Касание глазами одного из двоих.</summary>
public readonly record struct ContactEvent(Entity Self, Entity Other, ContactKind Kind, bool Trigger)
{
    public Vector3 Point { get; init; }
    public Vector3 Normal { get; init; }
    public float Speed { get; init; }
}

/// <summary>Физика мира. Мир о её устройстве ничего не знает.</summary>
public interface IPhysics : IDisposable
{
    void Step(float delta);

    /// <summary>Объект сейчас удалят.</summary>
    void Remove(Entity entity);

    /// <summary>Кто кого коснулся с прошлого кадра; Stay — кто касается сейчас.</summary>
    IReadOnlyList<ContactEvent> Contacts(ContactKind kind, bool trigger);

    IReadOnlyList<Entity> Inside(Vector3 center, float radius, ulong layers);

    /// <summary>Провести капсулу; упёрлась — скользит вдоль. force — с какой силой толкает предметы.</summary>
    void Slide(Entity self, ref Vector3 position, ref Vector3 velocity, in Capsule shape, float force, float delta);

    /// <summary>Провести шар (радиус 0 — луч), не замечая самого себя.</summary>
    SweepHit? Sweep(Entity self, Vector3 from, Vector3 way, float radius, ulong layers = ulong.MaxValue);
}
