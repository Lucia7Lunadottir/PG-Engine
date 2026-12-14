namespace PG.LogicGraph.Constructs;

public static partial class Values
{
    /// <summary>Текст, строка.</summary>
    public static readonly Construct Text = new("Values")
    {
        Out = { ["Value"] = "string" },
        Fields =
        {
            ["Value"] = Field.Text("") with { Lines = true },
        },
        Expr = "$Value",
    };
}
