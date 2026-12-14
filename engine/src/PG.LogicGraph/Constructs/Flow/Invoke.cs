namespace PG.LogicGraph.Constructs;

public static partial class Flow
{
    /// <summary>Вызвать событие.</summary>
    public static readonly Construct Invoke = new("Flow")
    {
        In = { ["Do"] = "flow" },
        Out = { ["Then"] = "flow" },
        Fields =
        {
            ["Name"] = Field.Choice("OnPressed") with { Source = "variables:Event", Tip = "переменная типа Event этого графа" },
        },
        Code = "%Name.Invoke();",
    };
}
