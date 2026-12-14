namespace PG.LogicGraph.Constructs;

public static partial class Maps
{
    /// <summary>Все ключи словаря.</summary>
    public static readonly Construct MapKeys = new("Maps")
    {
        Out = { ["Value"] = "array" },
        Fields =
        {
            ["Name"] = Field.Choice("") with { Source = "variables:map", Tip = "все ключи массивом (новый массив — не каждый кадр)" },
        },
        Expr = "PgValue.Keys(%Name)",
        Items = "any",
    };
}
