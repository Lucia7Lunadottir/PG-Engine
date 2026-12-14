using System.Numerics;

namespace PG.Logic;

public static partial class TimelineNodes
{
    /// <summary>Идёт ли Timeline.</summary>
    [LogicNode("Timeline")]
    public static bool TimelinePlaying(ObjectLink target) => target.Director.IsPlaying;
}
