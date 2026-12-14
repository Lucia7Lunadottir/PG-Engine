using System.Numerics;

namespace PG.Logic;

public static partial class TurnsNodes
{
    /// <summary>Номер раунда.</summary>
    [LogicNode("Turns", Out = "Value")]
    public static float Round() => (float)Turns.Round;
}
