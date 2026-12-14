using System.Numerics;

namespace PG.Logic;

public static partial class TurnsNodes
{
    /// <summary>Сколько действий осталось.</summary>
    [LogicNode("Turns", Out = "Value")]
    public static float ActionsLeft(ObjectLink target) => (float)Turns.ActionsLeft(target);
}
