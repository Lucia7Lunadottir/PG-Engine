namespace PG.LogicGraph.Constructs;

public static partial class Arrays
{
    /// <summary>Есть ли в массиве.</summary>
    public static readonly Construct Contains = new("Arrays")
    {
        In = { ["Array"] = "array", ["Value"] = "any" },
        Out = { ["Result"] = "bool" },
        Expr = "(Array.IndexOf($Array, $Value) >= 0)",
    };
}
