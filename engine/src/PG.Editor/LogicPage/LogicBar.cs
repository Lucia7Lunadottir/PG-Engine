using System.Text.Json;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.LogicPage;

/// <summary>
/// Полоса над графом «Логики»: «＋ Новая логика», «Свернуть в метод», «Собрать» и строка «что сейчас происходит»;
/// под ними — вопрос об имени (когда он нужен) и подсказка, как пользоваться (её 10.12: «как пользоваться непонятно»).
/// «Собрать» = сохранить граф, собрать его в C# и собрать скрипты: после этого компонент с именем логики можно
/// добавить объекту. У графа без файла «Собрать» сначала спрашивает имя — оно станет именем компонента.
/// </summary>
public sealed class LogicBar : VisualElement
{
    private readonly ILogicEdits edits;
    private readonly Label status = new();

    public LogicBar(ILogicEdits edits)
    {
        this.edits = edits;
        AddToClassList("lg-header");
        NewButton = new Button(AskNew) { text = EditorWords.Of("logic.new_short") };
        CollapseButton = new Button(AskCollapse) { text = EditorWords.Of("logic.collapse"), tooltip = EditorWords.Of("logic.collapse_tip") };
        BuildButton = new Button(Build) { text = EditorWords.Of("logic.build"), tooltip = EditorWords.Of("logic.build_hint") };
        BuildButton.AddToClassList("lg-build");
        status.AddToClassList("lg-status");
        var how = new Label(EditorWords.Of("logic.how"));
        how.AddToClassList("lg-how");
        var bar = new Row();
        bar.AddToClassList("lg-bar");
        bar.Add(NewButton);
        bar.Add(CollapseButton);
        bar.Add(BuildButton);
        bar.Add(status);
        Add(bar);
        Add(Asked);
        Add(how);
    }

    public Button NewButton { get; }

    public Button CollapseButton { get; }

    public Button BuildButton { get; }

    /// <summary>Вопрос об имени: новой логики, нового метода или графа без файла перед сборкой.</summary>
    public NameAsk Asked { get; } = new();

    /// <summary>Что сейчас написано рядом с «Собрать».</summary>
    public string Status => status.text;

    public void Show(LogicState state)
    {
        if (status.text != state.Status) status.text = state.Status;
    }

    private void AskNew() =>
        Asked.Ask(EditorWords.Of("logic.name_ask"), "Logic", name => edits.Call("logic_new", new() { ["name"] = name }));

    private void AskCollapse() =>
        Asked.Ask(EditorWords.Of("logic.collapse_ask"), "Method", name => edits.Call("logic_collapse", new() { ["name"] = name }));

    /// <summary>«Собрать»: редактор отвечает name, если у графа ещё нет файла, — тогда спросить имя и собрать с ним.</summary>
    private void Build()
    {
        var answer = edits.Call("logic_build", []);
        bool nameless = answer is { ValueKind: JsonValueKind.String } said && said.GetString() == "name";
        if (!nameless) return;
        Asked.Ask(EditorWords.Of("logic.name_ask"), "Logic", name => edits.Call("logic_build", new() { ["name"] = name }));
    }
}
