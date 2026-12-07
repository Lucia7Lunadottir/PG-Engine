using System.Numerics;

namespace PG;

/// <summary>Скорость тела, которое двигает физика. Поменяй её — тело полетит иначе. Метры в секунду.</summary>
public struct Velocity : IComponent
{
    public Vector3 Linear;
}

/// <summary>
/// Объекта только что коснулись. Висит на нём ровно один кадр: система с <c>in Touched touched</c>
/// сработает только для тех, кого задели (как OnCollisionEnter и OnTriggerEnter в Unity).
/// </summary>
public struct Touched : IComponent
{
    /// <summary>Кто коснулся.</summary>
    public Friflo.Engine.ECS.Entity Other;

    /// <summary>Касание зоны (IsTrigger), а не удар.</summary>
    public bool Trigger;
}

/// <summary>Куда попал луч.</summary>
public readonly record struct RayHit(Friflo.Engine.ECS.Entity Entity, Vector3 Point, Vector3 Normal);

/// <summary>Во что упёрся шар. Fraction — какую долю пути он прошёл.</summary>
public readonly record struct SweepHit(Vector3 Point, Vector3 Normal, float Fraction);

/// <summary>Капсула персонажа: на какой высоте над его точкой середины её концов.</summary>
public readonly record struct Capsule(float Bottom, float Top, float Radius);

/// <summary>Физика мира. Мир о её устройстве ничего не знает.</summary>
public interface IPhysics : IDisposable
{
    void Step(float delta);

    RayHit? Ray(Vector3 from, Vector3 way);

    /// <summary>Провести капсулу; упёрлась — скользит вдоль. force — с какой силой толкает предметы.</summary>
    void Slide(Friflo.Engine.ECS.Entity self, ref Vector3 position, ref Vector3 velocity, in Capsule shape, float force, float delta);

    /// <summary>Провести шар (радиус 0 — луч), не замечая самого себя.</summary>
    SweepHit? Sweep(Friflo.Engine.ECS.Entity self, Vector3 from, Vector3 way, float radius);
}
