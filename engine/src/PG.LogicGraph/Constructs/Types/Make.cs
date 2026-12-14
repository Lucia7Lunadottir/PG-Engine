namespace PG.LogicGraph.Constructs;

public static partial class Types
{
    /// <summary>Собрать свою структуру из полей.</summary>
    public static readonly Construct Make = new("Types")
    {
        Out = { ["Value"] = "any" },
        Fields =
        {
            ["Type"] = Field.Choice("") with { Source = "structs", Tip = "своя структура: вход на каждое её поле" },
        },
    };
}
