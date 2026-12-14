namespace PG.LogicGraph.Constructs;

public static partial class Grid
{
    /// <summary>Идти по пути.</summary>
    public static readonly Construct Walk = new("Grid")
    {
        In = { ["Do"] = "flow", ["Path"] = "array", ["Speed"] = "float" },
        Out = { ["Completed"] = "flow" },
        Fields =
        {
            ["Speed"] = Field.Float(3) with { Min = 0.01, Max = 100 },
        },
    };
}
