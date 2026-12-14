namespace PG.LogicGraph.Constructs;

public static partial class Values
{
    /// <summary>Где объект, место.</summary>
    public static readonly Construct Position = new("Values")
    {
        Out = { ["Value"] = "vector3" },
        Expr = "transform.Position",
    };
}
