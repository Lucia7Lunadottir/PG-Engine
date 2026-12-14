using System.Numerics;

namespace PG.Logic;

public static partial class TimelineNodes
{
    /// <summary>Перемотать Timeline на секунду Time.</summary>
    [LogicNode("Timeline")]
    public static void SetTimelineTime(ObjectLink target, float time = 0)
    {
        var director = target.Director;
        director.Time = time;
    }
}
