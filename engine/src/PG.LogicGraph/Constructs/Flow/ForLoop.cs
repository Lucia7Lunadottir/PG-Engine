namespace PG.LogicGraph.Constructs;

public static partial class Flow
{
    /// <summary>Цикл от и до, for.</summary>
    public static readonly Construct ForLoop = new("Flow")
    {
        In = { ["Do"] = "flow", ["First"] = "float", ["Last"] = "float" },
        Out = { ["Body"] = "flow", ["Index"] = "float", ["Completed"] = "flow" },
        Outs = { ["Index"] = "i_@" },
        Fields =
        {
            ["First"] = Field.Int(0),
            ["Last"] = Field.Int(9),
        },
    };
}
