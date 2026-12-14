using System.Numerics;

namespace PG.Logic;

public static partial class TurnsNodes
{
    /// <summary>Закончить ход.</summary>
    [LogicNode("Turns")]
    public static void EndTurn()
    {
        Turns.End();
    }
}
