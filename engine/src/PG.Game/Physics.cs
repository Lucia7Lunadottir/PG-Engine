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

/// <summary>Физика мира. Мир о её устройстве ничего не знает.</summary>
public interface IPhysics : IDisposable
{
    void Step(float delta);
}
