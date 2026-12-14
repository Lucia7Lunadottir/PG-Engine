namespace PG.LogicGraph.Constructs;

public static partial class Objects
{
    /// <summary>Этот объект, я.</summary>
    public static readonly Construct Self = new("Objects")
    {
        Out = { ["Value"] = "object" },
        Expr = "self",
    };
}
