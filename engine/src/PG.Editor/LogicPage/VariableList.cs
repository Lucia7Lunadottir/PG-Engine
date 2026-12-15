using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.LogicPage;

/// <summary>
/// Переменные открытого графа — как My Blueprint в Unreal. Переменная — узел Variable: у компонента она становится полем
/// в «Свойствах» объекта. Щелчок по строке выделяет переменную (имя, тип и значение правятся в «Свойствах»),
/// двойной — ещё и показывает её узел в графе.
/// </summary>
public sealed class VariableList : LogicPanel
{
    public VariableList(ILogicEdits edits) : base(edits, "logic.variables")
    {
        Rows.Chosen += id => Pick(id, false);
        Rows.Twice += id => Pick(id, true);
        AddButton = new Button(() => Edits.Call("logic_variable_add", [])) { text = EditorWords.Of("logic.add_variable") };
        Add(Rows);
        Add(AddButton);
        Add(Hint("logic.variables_hint"));
    }

    public ChoiceRows Rows { get; } = new();

    public Button AddButton { get; }

    public override void Show(LogicState state)
    {
        List<(string, string)> items = [.. state.Variables.Select(v => (v.Id, $"{v.Name}   ·   {v.Type}"))];
        HashSet<string> on = [.. state.Variables.Where(v => v.On).Select(v => v.Id)];
        Rows.Show(items, on);
    }

    private void Pick(string id, bool show) => Edits.Call("logic_variable_pick", new() { ["id"] = id, ["show"] = show });
}
