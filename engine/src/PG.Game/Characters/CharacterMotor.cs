using System.Numerics;
using Friflo.Engine.ECS;

namespace PG;

/// <summary>
/// Проводит персонажа по миру. Капсула приподнята на высоту ступеньки, поэтому о ступеньки не спотыкается,
/// а землю под ногами ищет шар, опущенный от головы.
/// </summary>
internal readonly struct CharacterMotor(IPhysics physics)
{
    private const float Skin = .05f, FastestFall = -55f, ProbeSize = .9f;

    public void Move(Entity entity, in Character c, in CharacterBody body, ref Transform t, ref CharacterState s, float delta)
    {
        float radius = body.Radius, step = Math.Clamp(c.StepHeight, .02f, Math.Max(.02f, body.Height - 2 * radius - .01f));
        float bottom = body.Feet + step + radius, top = Math.Max(bottom + .001f, body.Feet + body.Height - radius);
        s.Velocity.Y = Math.Max(s.Velocity.Y, FastestFall);
        bool stood = s.Grounded;
        physics.Slide(entity, ref t.Position, ref s.Velocity, new Capsule(bottom, top, radius), c.PushForce, delta);
        s.Grounded = false;
        if (s.Velocity.Y > .01f) return;         // летим вверх

        float probe = radius * ProbeSize, reach = top - body.Feet - probe + (stood ? step : Skin);
        var from = t.Position + Vector3.UnitY * top;
        if (physics.Sweep(entity, from, -Vector3.UnitY * reach, probe) is not { } hit) return;
        float ground = from.Y - reach * hit.Fraction - probe, feet = t.Position.Y + body.Feet;
        if (Walkable(entity, c, hit, t.Position))
        {
            t.Position.Y += ground - feet;
            s.Velocity.Y = 0;
            s.Grounded = true;
        }
        else if (feet < ground)                 // слишком круто: съезжаем
        {
            t.Position.Y += ground - feet;
            float into = Vector3.Dot(s.Velocity, hit.Normal);
            if (into < 0) s.Velocity -= hit.Normal * into;
        }
    }

    private bool Walkable(Entity entity, in Character c, in SweepHit hit, Vector3 center)
    {
        float least = MathF.Cos(c.MaxSlope * (MathF.PI / 180f));
        if (hit.Normal.Y >= least) return true;
        // край ступеньки кажется шару крутым: посмотрим, что за краем
        var outward = new Vector3(hit.Point.X - center.X, 0, hit.Point.Z - center.Z);
        if (outward.LengthSquared() < 1e-6f) return false;
        var above = hit.Point + Vector3.Normalize(outward) * .03f + Vector3.UnitY * .1f;
        return physics.Sweep(entity, above, new Vector3(0, -.15f, 0), 0) is { } edge && edge.Normal.Y >= least;
    }
}
