namespace PG.Logic;

public static partial class UINodes
{
    /// <summary>Поменять надпись Text на холсте. Можно подвести что угодно — число, вектор: станет текстом.</summary>
    [LogicNode("UI")]
    public static void SetUiText(ObjectLink target, [TextArea, Default("Привет")] object? text = null)
    {
        var label = target.Get<PG.UI.Text>();
        label.Value = text?.ToString() ?? "";
        target.Set(label);
    }
}
