namespace PG.LogicGraph.Constructs;

public static partial class UI
{
    /// <summary>Страница HTML: полоса прогресса.</summary>
    public static readonly Construct PageProgress = new("UI")
    {
        In = { ["Do"] = "flow", ["Value"] = "float" },
        Out = { ["Then"] = "flow" },
        Fields =
        {
            ["Selector"] = Field.Text("#hp"),
            ["Value"] = Field.Float(1),
        },
        Code = "Ui.SetProgress(\"%Selector\", $Value);",
    };
}
