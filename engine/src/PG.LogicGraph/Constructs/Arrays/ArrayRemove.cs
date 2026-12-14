namespace PG.LogicGraph.Constructs;

public static partial class Arrays
{
    /// <summary>Убрать из массива.</summary>
    public static readonly Construct ArrayRemove = new("Arrays")
    {
        In = { ["Do"] = "flow", ["Value"] = "any" },
        Out = { ["Then"] = "flow" },
        Fields =
        {
            ["Name"] = Field.Choice("Targets") with { Source = "variables:[]", Tip = "переменная-массив этого графа" },
        },
        Code = "%Name = PgArray.Without(%Name, $Value);",
    };
}
