namespace PG.LogicGraph.Constructs;

public static partial class Actions
{
    /// <summary>Записать переменную.</summary>
    public static readonly Construct SetVariable = new("Actions")
    {
        In = { ["Do"] = "flow", ["Value"] = "any" },
        Out = { ["Then"] = "flow" },
        Fields =
        {
            ["Name"] = Field.Choice("Speed") with { Source = "variables", Tip = "переменная этого графа" },
            ["Value"] = Field.Float(0),
        },
        Code = "%Name = $Value;",
    };
}
