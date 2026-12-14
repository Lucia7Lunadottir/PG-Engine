namespace PG.LogicGraph.Constructs;

public static partial class Grid
{
    /// <summary>Куда можно дойти, клетки хода.</summary>
    public static readonly Construct ReachableCells = new("Grid")
    {
        In = { ["From"] = "vector3", ["Steps"] = "float", ["Who"] = "object" },
        Out = { ["Value"] = "array" },
        Fields =
        {
            ["Steps"] = Field.Float(4) with { Min = 0, Max = 1000 },
        },
        Expr = "Grid.ReachablePlaces($From, $Steps, $Who)",
        Items = "vector3",
    };
}
