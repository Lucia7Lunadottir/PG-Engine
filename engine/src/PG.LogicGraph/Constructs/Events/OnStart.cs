namespace PG.LogicGraph.Constructs;

public static partial class Events
{
    /// <summary>При старте: один раз.</summary>
    public static readonly Construct OnStart = new("Events")
    {
        Out = { ["Do"] = "flow" },
        Event = "start",
    };
}
