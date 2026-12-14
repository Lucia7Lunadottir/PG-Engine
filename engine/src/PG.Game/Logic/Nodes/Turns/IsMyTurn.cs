using System.Numerics;

namespace PG.Logic;

public static partial class TurnsNodes
{
    /// <summary>Мой ли ход.</summary>
    [LogicNode("Turns")]
    public static bool IsMyTurn(ObjectLink target) => Turns.IsTurnOf(target);
}
