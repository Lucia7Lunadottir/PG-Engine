namespace PG.LogicGraph.Constructs;

public static partial class Types
{
    /// <summary>Поменять одно поле переменной-структуры.</summary>
    public static readonly Construct SetMember = new("Types")
    {
        In = { ["Do"] = "flow", ["Value"] = "any" },
        Out = { ["Then"] = "flow" },
        Fields =
        {
            ["Name"] = Field.Choice("") with { Source = "variables:struct", Tip = "переменная-структура этого графа" },
            ["Member"] = Field.Choice("") with { Source = "members", Tip = "её поле" },
        },
        Code = "%Name.%Member = $Value;",
    };
}
