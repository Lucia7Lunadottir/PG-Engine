namespace PG.LogicGraph.Constructs;

public static partial class Flow
{
    /// <summary>Вызвать метод логики другого объекта, с результатом.</summary>
    public static readonly Construct CallOn = new("Flow")
    {
        In = { ["Do"] = "flow", ["Target"] = "object" },
        Out = { ["Then"] = "flow" },
        Fields =
        {
            ["Logic"] = Field.Choice("") with { Source = "logics", Tip = "логика (компонент) того объекта" },
            ["Method"] = Field.Choice("") with { Source = "foreign_methods", Tip = "её метод: сколько угодно значений и результат" },
        },
    };
}
