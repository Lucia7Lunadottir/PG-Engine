namespace PG.LogicGraph.Constructs;

public static partial class Arrays
{
    /// <summary>Очистить массив.</summary>
    public static readonly Construct ArrayClear = new("Arrays")
    {
        In = { ["Do"] = "flow" },
        Out = { ["Then"] = "flow" },
        Fields =
        {
            ["Name"] = Field.Choice("Targets") with { Source = "variables:[]", Tip = "переменная-массив этого графа" },
        },
        Code = "%Name = [];",
    };
}
