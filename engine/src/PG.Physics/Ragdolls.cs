using System.Numerics;
using Friflo.Engine.ECS;
using PG.Core.Animation;

namespace PG.Simulation;

/// <summary>Кость тряпичной куклы: отрезок в мире (от сустава до следующего) и на ком висит; Parent −1 — корень (таз).</summary>
public readonly record struct RagdollPart(Vector3 From, Vector3 To, float Radius, int Parent);

/// <summary>
/// Тряпичная кукла: по капсуле на кость, шаровые суставы с конусом. Части куклы друг с другом не сталкиваются
/// (своим слоем): руки у тела при падении не расталкивают его. Остальной мир они задевают как обычные тела.
/// </summary>
public sealed unsafe partial class PhysicsWorld
{
    /// <summary>Слой частей кукол: их маска его не содержит.</summary>
    public const ulong RagdollLayer = 1UL << 63;

    private const float Cone = 55 * MathF.PI / 180, Twist = 30 * MathF.PI / 180;

    private readonly Dictionary<int, ulong[]> ragdolls = [];

    public bool HasRagdoll(Entity owner) => ragdolls.ContainsKey(owner.Id);

    /// <summary>Сделать куклу. mass — вся, делится по объёму частей; velocity — с какой скоростью летел персонаж.</summary>
    public void MakeRagdoll(Entity owner, IReadOnlyList<RagdollPart> parts, float mass, Vector3 velocity, ulong collidesWith = ulong.MaxValue)
    {
        RemoveRagdoll(owner);
        float volume = parts.Sum(Volume);
        var made = new ulong[parts.Count];
        var turns = new Quaternion[parts.Count];
        for (int i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            float length = Vector3.Distance(part.From, part.To);
            turns[i] = RagdollTurn(part);
            var desc = new Native.BodyDesc
            {
                Motion = (int)Motion.Dynamic,
                Shape = (int)Shape.Capsule,
                User = -1,
                Position = (part.From + part.To) / 2,
                Rotation = turns[i],
                Velocity = velocity,
                Size = new Vector3(2 * part.Radius, Math.Max(length, 2 * part.Radius + .01f), 2 * part.Radius),
                Mass = Math.Max(.05f, mass * (volume > 0 ? Volume(part) / volume : 1f / parts.Count)),
                Friction = .8f,
                Gravity = 1,
                Layer = RagdollLayer,
                CollidesWith = collidesWith & ~RagdollLayer,
                Scale = Vector3.One,
            };
            made[i] = Native.pg_body_create(world, &desc);
        }
        for (int i = 0; i < parts.Count; i++)
            if (parts[i].Parent >= 0) Join(parts, made, turns, parts[i].Parent, i, mass);
        ragdolls[owner.Id] = made;
    }

    /// <summary>Где сейчас части куклы, в том же порядке; false — куклы нет.</summary>
    public bool RagdollPoses(Entity owner, Span<(Vector3 Position, Quaternion Rotation)> into)
    {
        if (!ragdolls.TryGetValue(owner.Id, out var made)) return false;
        for (int i = 0; i < made.Length && i < into.Length; i++)
        {
            Vector3 position;
            Quaternion rotation;
            Native.pg_body_pose(made[i], &position, &rotation);
            into[i] = (position, rotation);
        }
        return true;
    }

    /// <summary>Как кукла поворачивает часть: ось Y части — вдоль кости.</summary>
    public static Quaternion RagdollTurn(RagdollPart part) =>
        Rotations.Between(Vector3.UnitY, Vector3.Distance(part.From, part.To) > 1e-5f ? Vector3.Normalize(part.To - part.From) : Vector3.UnitY);

    public void RemoveRagdoll(Entity owner)
    {
        if (!ragdolls.Remove(owner.Id, out var made)) return;
        foreach (ulong body in made) Native.pg_body_destroy(body);       // суставы физика убирает вместе с телами
    }

    private static float Volume(RagdollPart part) => MathF.PI * part.Radius * part.Radius * (Vector3.Distance(part.From, part.To) + 4f / 3 * part.Radius);

    private void Join(IReadOnlyList<RagdollPart> parts, ulong[] made, Quaternion[] turns, int parent, int child, float mass)
    {
        var at = parts[child].From;
        var direction = parts[child].To - parts[child].From;
        var frame = Rotations.Between(Vector3.UnitZ, direction.LengthSquared() > 1e-10f ? Vector3.Normalize(direction) : Vector3.UnitY);
        var parentPlace = (parts[parent].From + parts[parent].To) / 2;
        var childPlace = (parts[child].From + parts[child].To) / 2;
        var backA = Quaternion.Inverse(turns[parent]);
        var backB = Quaternion.Inverse(turns[child]);
        var desc = new Native.JointDesc
        {
            Kind = (int)JointKind.Ball,
            User = -1,
            A = made[parent],
            B = made[child],
            AnchorA = Vector3.Transform(at - parentPlace, backA),
            RotationA = Quaternion.Normalize(backA * frame),
            AnchorB = Vector3.Transform(at - childPlace, backB),
            RotationB = Quaternion.Normalize(backB * frame),
            Limited = 1,
            Low = Cone,
            High = Twist,
            Friction = .02f * mass,         // суставы чуть тугие: кукла падает, а не болтается
        };
        Native.pg_joint_create(world, &desc);
    }
}
