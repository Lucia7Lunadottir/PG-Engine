using System.Numerics;
using Friflo.Engine.ECS;

namespace PG.Simulation;

public enum Motion { Static, Kinematic, Dynamic }

public enum Shape { Box, Sphere, Capsule, Land, Cylinder, Mesh }

/// <summary>Из чего сделать тело.</summary>
public sealed record BodySetup
{
    public Motion Motion { get; init; }
    public Shape Shape { get; init; }
    public Vector3 Position { get; init; }
    public Quaternion Rotation { get; init; } = Quaternion.Identity;
    public Vector3 Size { get; init; } = Vector3.One;
    public Vector3 Center { get; init; }
    /// <summary>Слой тела и с кем оно сталкивается, битами.</summary>
    public ulong Layer { get; init; } = 1;
    public ulong CollidesWith { get; init; } = ulong.MaxValue;
    public bool Sensor { get; init; }
    public bool LockRotation { get; init; }
    /// <summary>2D: ходит только в плоскости XY мира и вертится только вокруг Z (Rigidbody2D).</summary>
    public bool Planar { get; init; }
    public float Mass { get; init; } = 1f;
    public float Friction { get; init; } = .6f;
    public float Bounce { get; init; }
    public float Gravity { get; init; } = 1f;
    public float[]? Heights { get; init; }

    /// <summary>Форма модели для Shape.Mesh; null — вместо неё коробка.</summary>
    public SolidShape? Solid { get; init; }
    public Vector3 SolidScale { get; init; } = Vector3.One;

    /// <summary>На сколько тело сдвинуто от точки объекта. У земли: её тело начинается в углу.</summary>
    public Vector3 Offset { get; init; }

    /// <summary>Где стоит родитель: Transform ребёнка считается от него. Сам родитель в игре двигаться не должен.</summary>
    public PG.Core.Transform Home { get; init; } = PG.Core.Transform.Identity;

    /// <summary>Место в мире по месту у родителя.</summary>
    public Vector3 Place(Vector3 local) => Home.Position + Vector3.Transform(local * Home.Scale, Home.Rotation);

    /// <summary>Тело едет за Transform объекта. Нет — у детей: их Transform считается от родителя, а не от мира.</summary>
    public bool Follows { get; init; } = true;
}

/// <summary>Тело объекта и то, что физика записала ему в прошлый раз: так видно, что изменил код игры.</summary>
internal sealed class Body(ulong id, Entity entity, Motion motion, Vector3 offset, bool follows)
{
    public ulong CollidesWith = ulong.MaxValue;
    public PG.Core.Transform Home = PG.Core.Transform.Identity;

    public Vector3 ToWorld(Vector3 local) => Home.Position + Vector3.Transform(local * Home.Scale, Home.Rotation);

    public Vector3 ToLocal(Vector3 place) => Vector3.Transform(place - Home.Position, Quaternion.Inverse(Home.Rotation)) / Home.Scale;
    public readonly Vector3 Offset = offset;
    public readonly bool Follows = follows;
    public readonly ulong Id = id;
    public readonly Entity Entity = entity;
    public readonly int EntityId = entity.Id;
    public readonly Motion Motion = motion;

    /// <summary>Форма куска земли в памяти физики; 0 — не земля.</summary>
    public nint Field;
    /// <summary>В прошлый раз тело вели: если больше не ведут, его надо остановить.</summary>
    public bool Driven;
    public Vector3 Position, Velocity;
    public Quaternion Rotation;
}
