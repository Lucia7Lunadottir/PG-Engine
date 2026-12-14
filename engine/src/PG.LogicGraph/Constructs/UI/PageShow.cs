namespace PG.LogicGraph.Constructs;

public static partial class UI
{
    /// <summary>Страница HTML: показать или спрятать.</summary>
    public static readonly Construct PageShow = new("UI")
    {
        In = { ["Do"] = "flow", ["Show"] = "bool" },
        Out = { ["Then"] = "flow" },
        Fields =
        {
            ["Selector"] = Field.Text(".menu"),
            ["Show"] = Field.Bool(true),
        },
        Code = "Ui.Show(\"%Selector\", $Show);",
    };
}
