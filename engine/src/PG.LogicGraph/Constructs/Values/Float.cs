namespace PG.LogicGraph.Constructs;

public static partial class Values
{
    /// <summary>Число.</summary>
    public static readonly Construct Float = new("Values")
    {
        Out = { ["Value"] = "float" },
        Fields =
        {
            ["Value"] = Field.Float(1),
        },
        Expr = "$Value",
    };
}
