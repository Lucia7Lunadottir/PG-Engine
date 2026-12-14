using System.Numerics;

namespace PG.Logic;

public static partial class TimelineNodes
{
    /// <summary>Где сейчас Timeline, секунд.</summary>
    [LogicNode("Timeline", Out = "Time")]
    public static float TimelineTime(ObjectLink target) => target.Director.Time;
}
