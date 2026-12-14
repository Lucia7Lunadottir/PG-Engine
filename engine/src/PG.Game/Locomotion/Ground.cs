using PG.Core;

namespace PG;

/// <summary>Необычная земля: лёд, снег. Вешается на объект, по которому ходят. В World without Time — Surface Overrides.</summary>
[AddComponentMenu("physics")]
public struct GroundSurface : IComponent
{
    /// <summary>1 — как обычно, 0,7 — снег.</summary>
    [Default(1f)]
    [Min(0f)]
    public float SpeedMultiplier;

    /// <summary>Как быстро останавливается на льду; меньше — дольше едет.</summary>
    [Default(1.5f)]
    [Min(0f)]
    public float SlideFriction;

    /// <summary>Как быстро разгоняется на льду. 0 — не лёд.</summary>
    [Default(20f)]
    [Min(0f)]
    public float SlideForce;

    internal static GroundSurface Usual => new() { SpeedMultiplier = 1 };

    internal static GroundSurface Read(ComponentReader c) => new()
    {
        SpeedMultiplier = c.Float("SpeedMultiplier", 1),
        SlideFriction = c.Float("SlideFriction", 1.5f),
        SlideForce = c.Float("SlideForce", 20),
    };
}

/// <summary>Зона (Collider с IsTrigger), где бег не быстрее ходьбы × RunOfWalk: внутри дома.</summary>
[AddComponentMenu("physics")]
public struct RunLimitZone : IComponent
{
    [Default(2f)]
    [Min(1f)]
    [Max(100f)]
    public float RunOfWalk;

    internal static RunLimitZone Read(ComponentReader c) => new() { RunOfWalk = Math.Max(1, c.Float("RunOfWalk", 2)) };
}
