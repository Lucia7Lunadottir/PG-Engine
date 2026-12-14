namespace PG.LogicGraph.Constructs;

public static partial class Arrays
{
    /// <summary>Убрать из массива по номеру.</summary>
    public static readonly Construct ArrayRemoveAt = new("Arrays")
    {
        In = { ["Do"] = "flow", ["Index"] = "float" },
        Out = { ["Then"] = "flow" },
        Fields =
        {
            ["Name"] = Field.Choice("Targets") with { Source = "variables:[]", Tip = "переменная-массив этого графа" },
            ["Index"] = Field.Int(0),
        },
        Code = "%Name = PgArray.WithoutAt(%Name, $Index);",
    };
}
