using System.Text.Json;
using PG.Editor.Graphs;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.LogicPage;

/// <summary>
/// Вкладка «Логика» (Blueprint): тот же граф, что у шейдеров и VFX, а в его местах для своего — полоса «Собрать»
/// (<see cref="LogicBar"/>) и справа переменные, интерфейсы и свои типы.
/// <para>
/// Окно ничего не хранит: что показать вокруг графа, спрашивает командой logic_page_state, а кнопки просят редактор
/// командами logic_… (editor/pg_editor/app/remote_logic.py).
/// </para>
/// </summary>
public sealed class LogicGraphWindow : GraphWindow, ILogicEdits
{
    private static readonly string[] Words =
    [
        "logic.new_short", "logic.collapse", "logic.collapse_tip", "logic.collapse_ask", "logic.build", "logic.build_hint", "logic.how",
        "logic.name_ask", "logic.variables", "logic.add_variable", "logic.variables_hint", "logic.interfaces", "logic.add_interface",
        "logic.rename_interface", "logic.implements", "logic.interface_ask", "logic.interfaces_hint", "logic.types", "logic.add_enum",
        "logic.add_struct", "logic.rename_type", "logic.type_ask", "logic.types_hint", "logic.kind_enum", "logic.kind_struct",
    ];

    private readonly List<LogicPanel> panels = [];
    private LogicBar bar = null!;
    private string shape = "";

    protected override string Section => "logic";

    /// <summary>Полоса над графом.</summary>
    public LogicBar Bar => bar;

    /// <summary>Разделы панели справа: переменные, интерфейсы, свои типы.</summary>
    public IReadOnlyList<LogicPanel> Panels => panels;

    public override void CreateGUI()
    {
        EditorWords.Load(Words);        // до постройки: надписи кнопок нужны сразу
        base.CreateGUI();
    }

    protected override VisualElement Header() => bar = new LogicBar(this);

    protected override VisualElement Blackboard()
    {
        panels.AddRange([new VariableList(this), new InterfaceList(this), new TypeList(this)]);
        var side = new ScrollView();
        foreach (var panel in panels) side.Add(panel);
        return side;
    }

    /// <summary>Перечитать то, что вокруг графа. Ответ тот же, что в прошлый раз, — ничего не трогаем.</summary>
    protected override void LoadAround()
    {
        JsonElement answer;
        try
        {
            answer = ExtensionHost.Current.Bridge.Call("logic_page_state", []);
        }
        catch (EditorException)
        {
            return;
        }
        string now = answer.GetRawText();
        if (now == shape) return;
        shape = now;
        var state = LogicState.Read(answer);
        bar.Show(state);
        foreach (var panel in panels) panel.Show(state);
    }

    public JsonElement? Call(string command, Dictionary<string, object?> with)
    {
        JsonElement? answer = null;
        try
        {
            answer = ExtensionHost.Current.Bridge.Call(command, with);
        }
        catch (EditorException)
        {
        }
        Reload();
        return answer;
    }
}
