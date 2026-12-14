namespace PG.LogicGraph.Constructs;

public static partial class Events
{
    /// <summary>Мой ход начался, пошаговая.</summary>
    public static readonly Construct OnTurnStart = new("Events")
    {
        Out = { ["Do"] = "flow" },
        Event = "callback",
        Method = "OnTurnStart",
    };
}
