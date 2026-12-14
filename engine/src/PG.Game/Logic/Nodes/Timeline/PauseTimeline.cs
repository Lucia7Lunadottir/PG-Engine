using System.Numerics;

namespace PG.Logic;

public static partial class TimelineNodes
{
    /// <summary>Timeline на паузу.</summary>
    [LogicNode("Timeline")]
    public static void PauseTimeline(ObjectLink target)
    {
        target.Director.Pause();
    }
}
