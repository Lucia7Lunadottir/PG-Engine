using System.Numerics;

namespace PG.Logic;

public static partial class TurnsNodes
{
    /// <summary>Сколько шагов осталось.</summary>
    [LogicNode("Turns", Out = "Value")]
    public static float MovesLeft(ObjectLink target) => (float)Turns.MovesLeft(target);
}
