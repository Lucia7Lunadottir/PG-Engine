namespace PG.LogicGraph.Constructs;

public static partial class Turns
{
    /// <summary>Потратить шаги (если можно).</summary>
    public static readonly Construct SpendMoves = new("Turns")
    {
        In = { ["Do"] = "flow", ["Target"] = "object", ["Count"] = "float" },
        Out = { ["True"] = "flow", ["False"] = "flow" },
        Fields =
        {
            ["Count"] = Field.Int(1) with { Min = 0, Max = 100 },
        },
        Branch = "Turns.SpendMoves($Target, (int)$Count)",
    };
}
