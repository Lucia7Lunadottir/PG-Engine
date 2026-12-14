namespace PG.LogicGraph.Constructs;

public static partial class Turns
{
    /// <summary>Потратить действие (если можно).</summary>
    public static readonly Construct SpendAction = new("Turns")
    {
        In = { ["Do"] = "flow", ["Target"] = "object", ["Count"] = "float" },
        Out = { ["True"] = "flow", ["False"] = "flow" },
        Fields =
        {
            ["Count"] = Field.Int(1) with { Min = 0, Max = 100 },
        },
        Branch = "Turns.Spend($Target, (int)$Count)",
    };
}
