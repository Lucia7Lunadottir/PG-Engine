using System.Numerics;

namespace PG.Logic;

public static partial class TimelineNodes
{
    /// <summary>Длина Timeline, секунд.</summary>
    [LogicNode("Timeline", Out = "Length")]
    public static float TimelineLength(ObjectLink target) => target.Director.Length;
}
