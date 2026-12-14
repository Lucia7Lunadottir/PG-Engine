namespace PG.LogicGraph.Constructs;

public static partial class Maps
{
    /// <summary>Взять из словаря по ключу.</summary>
    public static readonly Construct MapGet = new("Maps")
    {
        In = { ["Key"] = "string" },
        Out = { ["Value"] = "any" },
        Fields =
        {
            ["Name"] = Field.Choice("") with { Source = "variables:map", Tip = "переменная-словарь; нет ключа — пустое значение" },
            ["Key"] = Field.Text(""),
        },
        Expr = "PgValue.Get(%Name, $Key)",
    };
}
