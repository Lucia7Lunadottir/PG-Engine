using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>
/// Карточка компонента: стрелка с названием, галочка «включён», ⋮ с действиями; под ними поля.
/// Действия пока строкой под заголовком: всплывающих меню в интерфейсе ещё нет.
/// </summary>
public sealed class ComponentCard : VisualElement
{
    private readonly Foldout body;
    private readonly Row actions = new();

    /// <summary>Сюда кладут поля.</summary>
    public VisualElement Fields => body;

    public ComponentCard(SceneObject target, string component) : this([target], component) { }

    /// <summary>Карточка у нескольких выделенных: галочка и действия — всем сразу (одна отмена на нажатие).</summary>
    public ComponentCard(IReadOnlyList<SceneObject> all, string component)
    {
        var target = all[^1];
        void Each(Action<SceneObject> act) { foreach (var t in all) act(t); }
        AddToClassList("pg-card");
        style.flexDirection = FlexDirection.Column;
        body = new Foldout { text = Schema.Label(component) };
        bool fixedPart = component == "Transform";             // Transform не выключают и не убирают
        var head = new Row();
        head.AddToClassList("pg-card-head");
        if (!fixedPart)
        {
            var on = new Toggle { value = target.IsOn(component) };
            on.RegisterValueChangedCallback(e => Each(t => t.SetOn(component, e.newValue)));
            on.tooltip = EditorWords.Of("inspector.enabled");
            head.Add(on);
            Bindings.Watch(on, () =>
            {
                on.SetValueWithoutNotify(target.IsOn(component));
                on.showMixedValue = all.Select(t => t.IsOn(component)).Distinct().Count() > 1;
            });
        }
        var more = new Button(() => actions.style.display = actions.style.display.value == DisplayStyle.None ? DisplayStyle.Flex : DisplayStyle.None) { text = "⋮" };
        more.AddToClassList("pg-more");
        head.Add(more);
        actions.AddToClassList("pg-actions");
        actions.style.display = DisplayStyle.None;
        // порядок и черты между группами — как в меню старых «Свойств»: сбросить | выше, ниже | копировать, вставить | убрать | код
        var menu = new List<(string Text, Action Act)>();
        void Item(string text, Action act, bool line = false)
        {
            if (line) menu.Add(("-", () => { }));
            menu.Add((text, act));
            Action(actions, text, act);
        }
        Item(EditorWords.Of("component.reset"), () => Each(t => t.ResetComponent(component)));
        if (!fixedPart)                                 // Transform всегда первый и всегда есть
        {
            Item(EditorWords.Of("component.up"), () => Each(t => t.MoveComponent(component, -1)), line: true);
            Item(EditorWords.Of("component.down"), () => Each(t => t.MoveComponent(component, 1)));
        }
        Item(EditorWords.Of("component.copy"), () => target.CopyComponent(component), line: true);
        Item(EditorWords.Of("component.paste"), () => Each(t => t.PasteComponent(component)));
        if (!fixedPart) Item(EditorWords.Of("component.remove"), () => Each(t => t.RemoveComponent(component)), line: true);
        bool script = Schema.GroupOf(component).Key == "scripts";
        if (script) Item(EditorWords.Of("inspector.code"), () => OpenCode(component), line: true);
        // редактору (виджеты Qt): «⋮» открывает настоящее меню; выбранный пункт приходит сюда номером
        more.Node.Set("type", "menu");
        more.Node.Set("options", string.Join("\n", menu.Select(m => m.Text)));
        more.Node.Changed += chosen =>
        {
            if (int.TryParse(chosen, out int n) && n >= 0 && n < menu.Count) menu[n].Act();
        };
        body.Add(actions);                              // действия — первой строкой под заголовком
        if (script)                                     // первая строка — сам скрипт, щелчок открывает код
        {
            var row = new Row();
            row.AddToClassList("unity-base-field");
            var title = new Label("Script");
            title.AddToClassList("unity-base-field__label");
            var file = new Button(() => OpenCode(component)) { text = $"{component}.cs", tooltip = EditorWords.Of("inspector.code") };
            file.AddToClassList("pg-script");
            row.Add(title);
            row.Add(file);
            body.Add(row);
        }
        Add(body);
        Add(head);                                      // поверх заголовка раскрывашки: рисуется и нажимается после неё
    }

    private static void OpenCode(string component) => ExtensionHost.Current.Bridge.Call("open_code", new() { ["component"] = component });

    private static void Action(Row into, string text, Action act)
    {
        var button = new Button(act) { text = text };
        button.AddToClassList("pg-action");
        into.Add(button);
    }
}
