using System.Numerics;

namespace PG.Logic;

public static partial class TurnsNodes
{
    /// <summary>Чья команда ходит.</summary>
    [LogicNode("Turns", Out = "Value")]
    public static string CurrentTeam() => Turns.Team;
}
