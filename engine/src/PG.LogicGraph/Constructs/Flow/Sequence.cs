namespace PG.LogicGraph.Constructs;

public static partial class Flow
{
    /// <summary>По очереди, последовательность.</summary>
    public static readonly Construct Sequence = new("Flow")
    {
        In = { ["Do"] = "flow" },
        Out = { ["First"] = "flow", ["Then"] = "flow" },
    };
}
