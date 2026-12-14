namespace PG.LogicGraph.Constructs;

public static partial class Arrays
{
    /// <summary>Элемент массива по номеру.</summary>
    public static readonly Construct GetItem = new("Arrays")
    {
        In = { ["Array"] = "array", ["Index"] = "float" },
        Out = { ["Value"] = "any" },
        Fields =
        {
            ["Index"] = Field.Int(0),
        },
        Expr = "PgArray.At($Array, $Index)",
    };
}
