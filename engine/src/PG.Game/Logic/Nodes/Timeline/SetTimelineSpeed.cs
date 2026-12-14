using System.Numerics;

namespace PG.Logic;

public static partial class TimelineNodes
{
    /// <summary>Скорость Timeline: 1 — обычно, 2 — вдвое быстрее, меньше нуля — назад.</summary>
    [LogicNode("Timeline")]
    public static void SetTimelineSpeed(ObjectLink target, float speed = 1)
    {
        var director = target.Director;
        director.Speed = speed;
    }
}
