namespace PG.LogicGraph.Constructs;

public static partial class Maps
{
    /// <summary>Положить в словарь по ключу.</summary>
    public static readonly Construct MapSet = new("Maps")
    {
        In = { ["Do"] = "flow", ["Key"] = "string", ["Value"] = "any" },
        Out = { ["Then"] = "flow" },
        Fields =
        {
            ["Name"] = Field.Choice("") with { Source = "variables:map", Tip = "переменная-словарь этого графа" },
            ["Key"] = Field.Text(""),
        },
        Code = "%Name[$Key] = $Value;",
    };
}
