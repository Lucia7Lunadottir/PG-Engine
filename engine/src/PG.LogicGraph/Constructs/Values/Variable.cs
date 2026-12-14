namespace PG.LogicGraph.Constructs;

public static partial class Values
{
    /// <summary>Переменная, поле в свойствах.</summary>
    public static readonly Construct Variable = new("Values")
    {
        Out = { ["Value"] = "any" },
        Fields =
        {
            ["Name"] = Field.Text("Speed"),
            ["Type"] = Field.Choice("float") with { Source = "types", Options = ["float", "bool", "Vector3", "Color", "Text", "Object", "Event", "Prefab", "float[]", "bool[]", "Text[]", "Vector3[]", "Object[]"], Tip = "что хранит: число, текст, объект, массив, словарь Text→… или свой тип (перечисление, структура)" },
            ["Float"] = Field.Float(2) with { When = new() { ["Type"] = ["float"] } },
            ["Bool"] = Field.Bool(false) with { When = new() { ["Type"] = ["bool"] } },
            ["Vector"] = Field.Vec3(0, 0, 0) with { When = new() { ["Type"] = ["Vector3"] } },
            ["Color"] = Field.Color("#ffffff") with { When = new() { ["Type"] = ["Color"] } },
            ["Text"] = Field.Text("") with { Lines = true, When = new() { ["Type"] = ["Text"] } },
        },
        Expr = "%Name",
        Variable = true,
    };
}
