namespace PG.LogicGraph.Constructs;

public static partial class Values
{
    /// <summary>Что угодно — текстом (число — с нужными знаками).</summary>
    public static readonly Construct ToText = new("Values")
    {
        In = { ["Value"] = "any" },
        Out = { ["Text"] = "string" },
        Fields =
        {
            ["Digits"] = Field.Int(2) with { Min = 0, Max = 9, Tip = "сколько знаков после запятой у чисел" },
        },
        Expr = "PgValue.Text((object)($Value), %Digits)",
    };
}
