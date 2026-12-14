namespace PG.LogicGraph.Constructs;

public static partial class Flow
{
    /// <summary>Пока, цикл while.</summary>
    public static readonly Construct While = new("Flow")
    {
        In = { ["Do"] = "flow", ["If"] = "bool" },
        Out = { ["Body"] = "flow", ["Completed"] = "flow" },
        Fields =
        {
            ["If"] = Field.Bool(true),
        },
    };
}
