namespace PG.LogicGraph.Constructs;

public static partial class Grid
{
    /// <summary>Путь по клеткам.</summary>
    public static readonly Construct GridPath = new("Grid")
    {
        In = { ["From"] = "vector3", ["To"] = "vector3", ["Who"] = "object" },
        Out = { ["Value"] = "array" },
        Expr = "Grid.PathTo($From, $To, $Who)",
        Items = "vector3",
    };
}
