namespace PG.LogicGraph.Constructs;

public static partial class Values
{
    /// <summary>Время кадра.</summary>
    public static readonly Construct DeltaTime = new("Values")
    {
        Out = { ["Value"] = "float" },
        Expr = "time.Delta",
    };
}
