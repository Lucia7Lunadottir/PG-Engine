namespace PG.LogicGraph.Constructs;

public static partial class Values
{
    /// <summary>Узел Bool.</summary>
    public static readonly Construct Bool = new("Values")
    {
        Out = { ["Value"] = "bool" },
        Fields =
        {
            ["Value"] = Field.Bool(true),
        },
        Expr = "$Value",
    };
}
