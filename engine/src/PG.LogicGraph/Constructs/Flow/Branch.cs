namespace PG.LogicGraph.Constructs;

public static partial class Flow
{
    /// <summary>Если, условие, ветвление.</summary>
    public static readonly Construct Branch = new("Flow")
    {
        In = { ["Do"] = "flow", ["If"] = "bool" },
        Out = { ["True"] = "flow", ["False"] = "flow" },
        Fields =
        {
            ["If"] = Field.Bool(true),
        },
    };
}
