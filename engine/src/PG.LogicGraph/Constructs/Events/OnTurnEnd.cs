namespace PG.LogicGraph.Constructs;

public static partial class Events
{
    /// <summary>Мой ход закончился.</summary>
    public static readonly Construct OnTurnEnd = new("Events")
    {
        Out = { ["Do"] = "flow" },
        Event = "callback",
        Method = "OnTurnEnd",
    };
}
