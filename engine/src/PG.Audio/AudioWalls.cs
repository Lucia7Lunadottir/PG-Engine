using System.Numerics;
using Friflo.Engine.ECS;

namespace PG.Sounds;

/// <summary>
/// Насколько звук загорожен. Пускаем пять лучей: вышли из-за угла — слышно не рывком, а по мере того, как открывается вид.
/// Загораживают только неподвижные стены: ящик, прохожий и сам герой — нет. Пол, на котором звук лежит, — тоже нет.
/// </summary>
internal sealed class AudioWalls(World world)
{
    private const float Every = .15f, Smooth = .35f, Around = .9f;      // метров в стороны расходятся лучи
    private const float Near = .8f;                                     // стена вплотную к звуку — это то, на чём он стоит

    private sealed class State
    {
        public float Wait, Goal, Now;
        public bool Fresh = true;
    }

    private readonly Dictionary<int, State> states = [];

    /// <summary>0 — слышно прямо, 1 — за глухой стеной.</summary>
    public float Between(Entity source, Vector3 at, Vector3 ears, Entity self, float delta)
    {
        if (world.Physics is not { } physics) return 0;
        if (!states.TryGetValue(source.Id, out var s))
            states[source.Id] = s = new State { Wait = source.Id % 8 * Every / 8 };
        s.Wait -= delta;
        if (s.Wait <= 0 || s.Fresh)
        {
            s.Wait = Every;
            s.Goal = Blocked(physics, source, at, ears, self);
            if (s.Fresh) s.Now = s.Goal;
            s.Fresh = false;
        }
        s.Now += (s.Goal - s.Now) * (1 - MathF.Exp(-delta / Smooth));
        return s.Now;
    }

    private float Blocked(IPhysics physics, Entity source, Vector3 at, Vector3 ears, Entity self)
    {
        var way = at - ears;
        float length = way.Length();
        if (length < Near * 2) return 0;
        var side = Vector3.Cross(way / length, Vector3.UnitY);
        side = side.LengthSquared() > .01f ? Vector3.Normalize(side) * Around : Vector3.UnitX * Around;
        int walls = 0;
        foreach (var shift in (ReadOnlySpan<Vector3>)[Vector3.Zero, side, -side, Vector3.UnitY * Around, Vector3.UnitY * (Around * 2)])
            if (Wall(physics, source, ears, at + shift, self)) walls++;
        return walls / 5f;
    }

    private bool Wall(IPhysics physics, Entity source, Vector3 from, Vector3 to, Entity self)
    {
        var way = to - from;
        if (physics.Sweep(self, from, way, 0) is not { } hit || hit.Entity == source) return false;
        if ((1 - hit.Fraction) * way.Length() < Near) return false;
        return hit.Entity.IsNull || world.IsStill(hit.Entity);
    }
}
