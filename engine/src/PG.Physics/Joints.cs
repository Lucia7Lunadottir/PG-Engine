using System.Numerics;
using Friflo.Engine.ECS;
using PG.Core;

namespace PG.Simulation;

/// <summary>Ball — шаровой сустав тряпичной куклы; в компоненте Joint его нет.</summary>
public enum JointKind { Fixed, Hinge, Slider, Spring, Rope, Ball }

/// <summary>Чем объект соединён с другим или с миром. Anchor и Axis — в координатах самого объекта, в метрах.</summary>
public sealed record JointSetup
{
    public JointKind Kind { get; init; }

    /// <summary>С кем; пусто — с миром.</summary>
    public string Connected { get; init; } = "";
    public Vector3 Anchor { get; init; }
    public Vector3 Axis { get; init; } = Vector3.UnitY;

    /// <summary>Другой конец верёвки или пружины: в координатах того, с кем соединили; у мира — сдвиг от начала.</summary>
    public Vector3 ConnectedAnchor { get; init; }
    public bool Limited { get; init; }

    /// <summary>Пределы: петля — радианы, ползунок — метры.</summary>
    public float Low { get; init; }
    public float High { get; init; }

    /// <summary>Упругость: сколько качаний в секунду. Ноль — без пружины.</summary>
    public float Hertz { get; init; }
    public float Damping { get; init; } = 1f;
    public float Friction { get; init; }

    /// <summary>Длина верёвки или пружины; ноль — как стоит сейчас.</summary>
    public float Length { get; init; }

    /// <summary>С какой силы рвётся, ньютоны; ноль — никогда.</summary>
    public float BreakForce { get; init; }

    /// <summary>Не сталкиваться с неподвижным вокруг: дверь не должна биться о собственную раму и пол.</summary>
    public bool IgnoresWalls { get; init; }
}

/// <summary>Читает из сцены соединения: компоненты Door и Joint.</summary>
public static class JointReader
{
    private const float Degrees = MathF.PI / 180f;

    public static readonly string[] Names = ["Door", "Joint"];

    /// <summary>body — тело этого объекта: по его размеру дверь находит свой край.</summary>
    public static JointSetup? Read(EntityRecord record, BodySetup body)
    {
        if (record.Components.TryGetValue("Door", out var door)) return Door(new ComponentReader(door), body);
        return record.Components.TryGetValue("Joint", out var joint) ? Joint(new ComponentReader(joint)) : null;
    }

    private static JointSetup Door(ComponentReader c, BodySetup body)
    {
        bool wide = body.Size.X >= body.Size.Z;
        float side = c.Text("Hinge", "Left") == "Right" ? .5f : -.5f;
        var edge = wide ? new Vector3(body.Size.X * side, 0, 0) : new Vector3(0, 0, body.Size.Z * side);
        float open = Math.Clamp(c.Float("OpenAngle", 110), 1, 175) * Degrees;
        return new JointSetup
        {
            Kind = JointKind.Hinge,
            Anchor = body.Center + edge,
            Axis = Vector3.UnitY,
            Limited = true,
            IgnoresWalls = true,
            Low = c.Bool("BothWays", true) ? -open : 0, High = open,
            Hertz = Math.Max(0, c.Float("CloseForce", .7f)), Friction = Math.Max(0, c.Float("Friction", .3f)),
        };
    }

    private static JointSetup Joint(ComponentReader c)
    {
        var kind = Enum.TryParse<JointKind>(c.Text("Kind", ""), out var chosen) ? chosen : JointKind.Fixed;
        float unit = kind == JointKind.Hinge ? Degrees : 1, a = c.Float("Min", -45) * unit, b = c.Float("Max", 45) * unit;
        return new JointSetup
        {
            Kind = kind,
            Connected = c.Text("Connected", ""),
            Anchor = c.Vector("Anchor", Vector3.Zero),
            ConnectedAnchor = c.Vector("ConnectedAnchor", Vector3.Zero),
            Axis = c.Text("Axis", "Y") switch { "X" => Vector3.UnitX, "Z" => Vector3.UnitZ, _ => Vector3.UnitY },
            Limited = c.Bool("UseLimits", false),
            Low = Math.Min(a, b),
            High = Math.Max(a, b),
            Hertz = Math.Max(0, c.Float("Spring", kind == JointKind.Spring ? 2 : 0)),
            Damping = Math.Max(0, c.Float("Damping", .3f)),
            Friction = Math.Max(0, c.Float("Friction", 0)),
            Length = Math.Max(0, c.Float("Length", 0)),
            BreakForce = Math.Max(0, c.Float("BreakForce", 0)),
        };
    }
}

public sealed unsafe partial class PhysicsWorld
{
    private const float ReleaseLimit = .99f * MathF.PI;
    private readonly Dictionary<int, ulong> joints = [];        // номер объекта -> соединение

    /// <summary>Соединить. other — с кем; пустой — с миром. У обоих уже должны быть тела.</summary>
    public void Connect(Entity entity, JointSetup setup, Entity other)
    {
        Disconnect(entity);
        if (!byEntity.TryGetValue(entity.Id, out int index) || bodies[index] is not { Motion: Motion.Dynamic } body)
            return;
        var held = !other.IsNull && byEntity.TryGetValue(other.Id, out int second) ? bodies[second] : null;
        if (!other.IsNull && held is null) return;
        var (at, turn) = PoseOf(body);
        var (heldAt, heldTurn) = held is null ? (Vector3.Zero, Quaternion.Identity) : PoseOf(held);
        var frame = Towards(setup.Kind == JointKind.Slider ? Vector3.UnitX : Vector3.UnitZ, setup.Axis);
        var point = at + Vector3.Transform(setup.Anchor, turn);
        bool line = setup.Kind is JointKind.Spring or JointKind.Rope;
        var hook = !line ? point : held is null ? point + setup.ConnectedAnchor : heldAt + Vector3.Transform(setup.ConnectedAnchor, heldTurn);
        var back = Quaternion.Inverse(heldTurn);
        var desc = new Native.JointDesc
        {
            Kind = (int)setup.Kind,
            User = entity.Id,
            A = held?.Id ?? 0,
            B = body.Id,
            AnchorA = Vector3.Transform(hook - heldAt, back),
            RotationA = Quaternion.Normalize(back * turn * frame),
            AnchorB = setup.Anchor, RotationB = frame,
            Limited = setup.Limited ? 1 : 0,
            Low = setup.Kind == JointKind.Hinge ? Math.Max(setup.Low, -ReleaseLimit) : setup.Low,
            High = setup.Kind == JointKind.Hinge ? Math.Min(setup.High, ReleaseLimit) : setup.High,
            Hertz = setup.Hertz,
            Damping = setup.Damping,
            Friction = setup.Friction,
            Length = setup.Length > 0 ? setup.Length : Math.Max(.05f, Vector3.Distance(hook, point)),
            Force = setup.BreakForce,
        };
        joints[entity.Id] = Native.pg_joint_create(world, &desc);
        if (!setup.IgnoresWalls) return;
        foreach (var wall in Inside(point, 2 * Vector3.Distance(Vector3.Zero, setup.Anchor) + 1, ulong.MaxValue))
            if (wall != entity && byEntity.TryGetValue(wall.Id, out int w) && bodies[w] is { Motion: Motion.Static } still)
                Native.pg_ignore(world, still.Id, body.Id);
    }

    public void Disconnect(Entity entity)
    {
        if (joints.Remove(entity.Id, out ulong joint)) Native.pg_joint_destroy(joint);
    }

    private (Vector3, Quaternion) PoseOf(Body body)
    {
        ref var t = ref body.Entity.GetComponent<Transform>();
        return (body.ToWorld(t.Position) + body.Offset, Quaternion.Normalize(body.Home.Rotation * t.Rotation));
    }

    private static Quaternion Towards(Vector3 from, Vector3 to)
    {
        float dot = Vector3.Dot(from, to);
        return dot > .999f ? Quaternion.Identity : Quaternion.Normalize(new Quaternion(Vector3.Cross(from, to), 1 + dot));
    }
}
