namespace PG.LogicGraph.Constructs;

public static partial class Arrays
{
    /// <summary>Длина массива.</summary>
    public static readonly Construct Length = new("Arrays")
    {
        In = { ["Array"] = "array" },
        Out = { ["Result"] = "float" },
        Expr = "$Array.Length",
    };
}
