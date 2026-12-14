namespace PG.LogicGraph.Constructs;

public static partial class Arrays
{
    /// <summary>Добавить в массив.</summary>
    public static readonly Construct ArrayAdd = new("Arrays")
    {
        In = { ["Do"] = "flow", ["Value"] = "any" },
        Out = { ["Then"] = "flow" },
        Fields =
        {
            ["Name"] = Field.Choice("Targets") with { Source = "variables:[]", Tip = "переменная-массив этого графа" },
        },
        Code = "%Name = PgArray.With(%Name, $Value);",
    };
}
