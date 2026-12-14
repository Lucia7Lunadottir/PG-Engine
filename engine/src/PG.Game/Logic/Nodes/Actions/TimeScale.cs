using System.Numerics;

namespace PG.Logic;

public static partial class ActionsNodes
{
    /// <summary>Скорость времени, замедление, пауза.</summary>
    [LogicNode("Actions")]
    public static void TimeScale(float scale = 1)
    {
        Time.Scale = scale;
    }
}
