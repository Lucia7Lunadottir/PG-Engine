using System.Numerics;
using Friflo.Engine.ECS;

namespace PG.Sounds;

/// <summary>Есть ли стена между звуком и ушами. Лучи дорогие, поэтому проверяем несколько раз в секунду, а меняем плавно.</summary>
internal sealed class AudioWalls(World world)
{
    private const float Every = .12f, Smooth = .15f;

    private sealed class State
    {
        public float Wait, Goal, Now;
        public bool Fresh = true;
    }

    private readonly Dictionary<int, State> states = [];

    /// <summary>0 — слышно прямо, 1 — за стеной.</summary>
    public float Between(Entity source, Vector3 at, Vector3 ears, float delta)
    {
        if (world.Physics is not { } physics) return 0;
        if (!states.TryGetValue(source.Id, out var s)) states[source.Id] = s = new State { Wait = source.Id % 8 * Every / 8 };
        s.Wait -= delta;
        if (s.Wait <= 0 || s.Fresh)
        {
            s.Wait = Every;
            s.Goal = Blocked(physics, source, at, ears) ? 1 : 0;
            if (s.Fresh) s.Now = s.Goal;
            s.Fresh = false;
        }
        s.Now += (s.Goal - s.Now) * (1 - MathF.Exp(-delta / Smooth));
        return s.Now;
    }

    private static bool Blocked(IPhysics physics, Entity source, Vector3 at, Vector3 ears)
    {
        var way = ears - at;
        if (way.LengthSquared() < .01f) return false;
        if (physics.Sweep(source, at, way, 0) is not { } hit) return false;
        // сам герой звук не загораживает: камера смотрит из-за его спины
        return hit.Entity.IsNull || !hit.Entity.HasComponent<CharacterController>();
    }
}
