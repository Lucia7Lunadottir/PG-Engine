namespace PG.LogicGraph.Constructs;

public static partial class Events
{
    /// <summary>Свой метод, функция: можно выбрать в событии.</summary>
    public static readonly Construct Method = new("Events")
    {
        Out = { ["Do"] = "flow" },
        Fields =
        {
            ["Name"] = Field.Text("Open"),
            ["Params"] = Field.List() with { Item = new() { ["Name"] = Field.Text("Value"), ["Type"] = Field.Choice("float") with { Source = "value_types", Options = ["float", "bool", "Text", "Vector3", "Color", "Object", "float[]", "bool[]", "Text[]", "Vector3[]", "Object[]"] } }, Tip = "что метод принимает: сколько угодно значений, у каждого имя и тип — станут выходами узла" },
            ["Returns"] = Field.Choice("none") with { Source = "value_types:none", Options = ["none", "float", "bool", "Text", "Vector3", "Color", "Object", "float[]", "bool[]", "Text[]", "Vector3[]", "Object[]"], Tip = "что метод отдаёт обратно: узел Return с Value" },
            ["Takes"] = Field.Hidden("none"),
        },
        Event = "method",
    };
}
