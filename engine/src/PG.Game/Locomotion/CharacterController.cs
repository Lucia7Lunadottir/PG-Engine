using System.Numerics;
using Friflo.Engine.ECS;
using PG.Core;

namespace PG;

/// <summary>
/// Проводит персонажа по миру, как Character Controller. Остальные части за кадр складывают сюда, куда хотят сдвинуться (Move),
/// а в конце кадра он сдвигается один раз. Капсула приподнята на высоту ступеньки, поэтому о ступеньки не спотыкается,
/// а землю под ногами ищет шар, опущенный от головы.
/// </summary>
[AddComponentMenu("hero")]
public struct CharacterController : IHeroPart
{
    /// <summary>На какую кручу ещё взойдёт, в градусах.</summary>
    [Default(50f)]
    [Min(0f)]
    [Max(89f)]
    public float SlopeLimit;

    /// <summary>На какую ступеньку взойдёт, в метрах.</summary>
    [Default(0.35f)]
    [Min(0f)]
    [Max(5f)]
    public float StepOffset;

    /// <summary>С какой силой толкает предметы.</summary>
    [Default(300f)]
    [Min(0f)]
    public float PushForce;

    /// <summary>Стоит на земле.</summary>
    public bool IsGrounded { get; private set; }

    /// <summary>Что под ногами.</summary>
    internal Entity Ground { get; private set; }

    /// <summary>Настоящая скорость, метров в секунду.</summary>
    public Vector3 Velocity { get; private set; }

    /// <summary>Летит по инерции: прыжок с разбега.</summary>
    public Vector3 Inertia { get; private set; }

    private Vector3 motion;
    private Vector3 steep;              // куда смотрит слишком крутой склон под ногами; ноль — такого нет
    private float drag;

    private const float Skin = .05f, ProbeSize = .9f;

    public void Read(ComponentReader c)
    {
        SlopeLimit = c.Float("SlopeLimit", 50);
        StepOffset = c.Float("StepOffset", .35f);
        PushForce = c.Float("PushForce", 300);
    }

    /// <summary>Сдвинуться на столько метров.</summary>
    public void Move(Vector3 way) => motion += way;

    /// <summary>Бросить: дальше летит само. drag — как быстро гаснет, 0 — никогда.</summary>
    public void Throw(Vector3 velocity, float slowing) => (Inertia, drag) = (Inertia + velocity, slowing);

    public void StopInertia() => Inertia = default;

    internal void Fly(float delta)
    {
        Move(Inertia * delta);
        Inertia *= MathF.Exp(-drag * delta);
    }

    /// <summary>Сдвинуться на всё, что накопилось.</summary>
    internal void Apply(IPhysics physics, Entity entity, in CharacterBody body, ref Transform t, float delta)
    {
        var velocity = motion / delta;
        bool up = motion.Y > 0, stood = IsGrounded;
        motion = default;
        if (steep != default) velocity = Against(Against(velocity, Vector3.Normalize(steep with { Y = 0 })), steep);      // вверх не взобраться, съезжаем
        float radius = body.Radius, step = Math.Clamp(StepOffset, .02f, Math.Max(.02f, body.Height - 2 * radius - .01f));
        float bottom = body.Feet + step + radius, top = Math.Max(bottom + .001f, body.Feet + body.Height - radius);
        physics.Slide(entity, ref t.Position, ref velocity, new Capsule(bottom, top, radius), PushForce, delta);
        (IsGrounded, Ground, steep) = (false, default, default);
        if (!up) Land(physics, entity, body, ref t, ref velocity, top, stood ? step : Skin);
        Velocity = velocity;
    }

    private void Land(IPhysics physics, Entity entity, in CharacterBody body, ref Transform t, ref Vector3 velocity, float top, float below)
    {
        float probe = body.Radius * ProbeSize, reach = top - body.Feet - probe + below;
        var from = t.Position + Vector3.UnitY * top;
        if (physics.Sweep(entity, from, -Vector3.UnitY * reach, probe) is not { } hit) return;
        float ground = from.Y - reach * hit.Fraction - probe, feet = t.Position.Y + body.Feet;
        if (Walkable(physics, entity, hit, t.Position))
        {
            t.Position.Y += ground - feet;
            velocity.Y = 0;
            (IsGrounded, Ground) = (true, hit.Entity);
        }
        else
        {
            if (hit.Normal.Y is > 0 and < .999f) steep = hit.Normal;
            if (feet < ground) t.Position.Y += ground - feet;
        }
    }

    /// <summary>Убрать из скорости то, что направлено в стену.</summary>
    private static Vector3 Against(Vector3 velocity, Vector3 wall) => velocity - wall * Math.Min(0, Vector3.Dot(velocity, wall));

    private readonly bool Walkable(IPhysics physics, Entity entity, in SweepHit hit, Vector3 center)
    {
        float least = MathF.Cos(SlopeLimit * Angles.Degrees);
        if (hit.Normal.Y >= least) return true;
        // край ступеньки кажется шару крутым: посмотрим, что за краем
        var outward = new Vector3(hit.Point.X - center.X, 0, hit.Point.Z - center.Z);
        if (outward.LengthSquared() < 1e-6f) return false;
        var above = hit.Point + Vector3.Normalize(outward) * .03f + Vector3.UnitY * .1f;
        return physics.Sweep(entity, above, new Vector3(0, -.15f, 0), 0) is { } edge && edge.Normal.Y >= least;
    }
}
