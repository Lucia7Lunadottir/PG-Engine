namespace PG.LogicGraph.Constructs;

public static partial class Values
{
    /// <summary>Время с начала.</summary>
    public static readonly Construct TotalTime = new("Values")
    {
        Out = { ["Value"] = "float" },
        Expr = "time.Total",
    };
}
