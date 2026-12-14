using System.Numerics;

namespace PG.Logic;

public static partial class TimelineNodes
{
    /// <summary>Остановить Timeline и вернуть в начало.</summary>
    [LogicNode("Timeline")]
    public static void StopTimeline(ObjectLink target)
    {
        target.Director.Stop();
    }
}
