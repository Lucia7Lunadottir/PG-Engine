namespace PG.LogicGraph.Constructs;

public static partial class Flow
{
    /// <summary>Для каждого в массиве, цикл.</summary>
    public static readonly Construct ForEach = new("Flow")
    {
        In = { ["Do"] = "flow", ["Array"] = "array" },
        Out = { ["Body"] = "flow", ["Item"] = "any", ["Index"] = "float", ["Completed"] = "flow" },
        Outs = { ["Item"] = "item_@", ["Index"] = "index_@" },
    };
}
