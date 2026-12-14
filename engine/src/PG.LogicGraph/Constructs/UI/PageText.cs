namespace PG.LogicGraph.Constructs;

public static partial class UI
{
    /// <summary>Страница HTML: текст элемента.</summary>
    public static readonly Construct PageText = new("UI")
    {
        In = { ["Do"] = "flow", ["Text"] = "any" },
        Out = { ["Then"] = "flow" },
        Fields =
        {
            ["Selector"] = Field.Text("#title"),
            ["Text"] = Field.Text("Привет") with { Lines = true },
        },
        Code = "Ui.SetText(\"%Selector\", ($Text).ToString());",
    };
}
