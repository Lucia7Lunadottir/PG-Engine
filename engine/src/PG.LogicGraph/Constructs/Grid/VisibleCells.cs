namespace PG.LogicGraph.Constructs;

public static partial class Grid
{
    /// <summary>Клетки, которые видно (туман войны).</summary>
    public static readonly Construct VisibleCells = new("Grid")
    {
        In = { ["From"] = "vector3", ["Radius"] = "float" },
        Out = { ["Value"] = "array" },
        Fields =
        {
            ["Radius"] = Field.Float(5) with { Min = 0, Max = 1000 },
        },
        Expr = "Grid.VisiblePlaces($From, $Radius)",
        Items = "vector3",
    };
}
