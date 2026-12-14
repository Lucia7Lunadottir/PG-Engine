namespace PG.LogicGraph.Constructs;

public static partial class Flow
{
    /// <summary>Вызвать метод логики или скрипта другого объекта: сколько угодно значений и результат.</summary>
    public static readonly Construct CallOn = new("Flow")
    {
        In = { ["Do"] = "flow", ["Target"] = "object" },
        Out = { ["Then"] = "flow" },
        Fields =
        {
            ["Logic"] = Field.Choice("") with { Source = "logics", Tip = "логика или скрипт (компонент) того объекта" },
            ["Method"] = Field.Choice("") with { Source = "foreign_methods", Tip = "метод: сколько угодно значений и результат (у скрипта — любой public-метод)" },
        },
    };
}
