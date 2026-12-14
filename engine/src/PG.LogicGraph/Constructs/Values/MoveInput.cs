namespace PG.LogicGraph.Constructs;

public static partial class Values
{
    /// <summary>Движение со стика и WASD.</summary>
    public static readonly Construct MoveInput = new("Values")
    {
        Out = { ["Value"] = "vector3" },
        Expr = "new Vector3(input.Move.X, 0, -input.Move.Y)",
        Input = true,
    };
}
