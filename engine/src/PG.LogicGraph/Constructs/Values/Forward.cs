namespace PG.LogicGraph.Constructs;

public static partial class Values
{
    /// <summary>Вперёд, направление.</summary>
    public static readonly Construct Forward = new("Values")
    {
        Out = { ["Value"] = "vector3" },
        Expr = "transform.Forward",
    };
}
