namespace PG.LogicGraph.Constructs;

public static partial class Types
{
    /// <summary>Значение своего перечисления.</summary>
    public static readonly Construct EnumValue = new("Types")
    {
        Out = { ["Value"] = "any" },
        Fields =
        {
            ["Type"] = Field.Choice("") with { Source = "enums", Tip = "своё перечисление" },
            ["Value"] = Field.Choice("") with { Source = "enum_values", Tip = "его значение" },
        },
        Expr = "%Type.%Value",
    };
}
