using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>
/// Карточка компонента, как в «Свойствах» Unity: стрелка с названием, галочка «включён», ⋮ с действиями; под ними поля.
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
        bool fixedPart = component == "Transform";             // как в Unity: Transform не выключают и не убирают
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
        Action(actions, EditorWords.Of("component.reset"), () => Each(t => t.ResetComponent(component)));
        Action(actions, EditorWords.Of("component.copy"), () => target.CopyComponent(component));
        Action(actions, EditorWords.Of("component.paste"), () => Each(t => t.PasteComponent(component)));
        if (!fixedPart)                                 // Transform всегда первый и всегда есть
        {
            Action(actions, EditorWords.Of("component.up"), () => Each(t => t.MoveComponent(component, -1)));
            Action(actions, EditorWords.Of("component.down"), () => Each(t => t.MoveComponent(component, 1)));
            Action(actions, EditorWords.Of("component.remove"), () => Each(t => t.RemoveComponent(component)));
        }
        bool script = Schema.GroupOf(component).Key == "scripts";
        if (script) Action(actions, EditorWords.Of("inspector.code"), () => OpenCode(component));
        body.Add(actions);                              // действия — первой строкой под заголовком
        if (script)                                     // как в Unity: первая строка — сам скрипт, щелчок открывает код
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
