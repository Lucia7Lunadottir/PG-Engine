namespace PG.LogicGraph.Constructs;

public static partial class Types
{
    /// <summary>Разобрать свою структуру на поля.</summary>
    public static readonly Construct Split = new("Types")
    {
        In = { ["Value"] = "any" },
        Fields =
        {
            ["Type"] = Field.Choice("") with { Source = "structs", Tip = "своя структура: выход на каждое её поле" },
        },
    };
}
