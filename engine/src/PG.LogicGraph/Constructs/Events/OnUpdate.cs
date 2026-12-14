namespace PG.LogicGraph.Constructs;

public static partial class Events
{
    /// <summary>Каждый кадр, обновление.</summary>
    public static readonly Construct OnUpdate = new("Events")
    {
        Out = { ["Do"] = "flow" },
        Event = "update",
    };
}
