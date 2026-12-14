namespace PG.LogicGraph.Constructs;

public static partial class Flow
{
    /// <summary>Вызвать свой метод.</summary>
    public static readonly Construct Call = new("Flow")
    {
        In = { ["Do"] = "flow" },
        Out = { ["Then"] = "flow" },
        Fields =
        {
            ["Name"] = Field.Choice("Open") with { Source = "methods", Tip = "свой метод этого графа (узел Method)" },
        },
    };
}
