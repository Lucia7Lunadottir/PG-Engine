namespace PG.LogicGraph.Constructs;

public static partial class Flow
{
    /// <summary>Ждать, пока придут все подключённые входы A–D, потом Completed; Reset — начать заново.</summary>
    public static readonly Construct Merge = new("Flow")
    {
        In = { ["A"] = "flow", ["B"] = "flow", ["C"] = "flow", ["D"] = "flow", ["Reset"] = "flow" },
        Out = { ["Completed"] = "flow" },
    };
}
