namespace PG.LogicGraph.Constructs;

public static partial class Flow
{
    /// <summary>Вернуть значение из метода, return.</summary>
    public static readonly Construct Return = new("Flow")
    {
        In = { ["Do"] = "flow", ["Value"] = "any" },
    };
}
