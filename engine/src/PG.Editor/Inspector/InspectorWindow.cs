using System.Text.Json;
using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>
/// «Свойства» на новом интерфейсе: имя объекта и его компоненты с полями по описанию (Schema). Правка идёт через редактор,
/// поэтому Ctrl+Z работает как раньше. Встроенное окно: открывает сам редактор (сообщение "open"), не меню.
/// </summary>
public sealed class InspectorWindow : EditorWindow
{
    private string shape = "";                      // что сейчас построено: объект и его компоненты
    private readonly List<(VisualElement Element, SchemaField Field, string Component)> rows = [];
    private SceneObject? shown;

    public override void CreateGUI()
    {
        titleContent = EditorWords.Of("panel.inspector");
        Schema.changed += Rebuild;
        Rebuild();
    }

    public override void OnSelectionChange() => Rebuild();

    /// <summary>Сцена поменялась: значения поля перечитали сами (Bindings); здесь — состав компонентов и «показывать, когда».</summary>
    public override void OnHierarchyChange()
    {
        if (Shape() != shape) Rebuild();
        else Reveal();
    }

    public override void OnDestroy() => Schema.changed -= Rebuild;

    private string Shape()
    {
        var target = Selection.Active;
        if (target is null) return "";
        try
        {
            return target.Id + "|" + string.Join(",", target.Components) + "|" + Schema.Components.Count;
        }
        catch (Exception e) when (e is EditorException or InvalidOperationException or KeyNotFoundException)
        {
            return "";
        }
    }

    private void Rebuild()
    {
        var root = rootVisualElement;
        root.Clear();
        rows.Clear();
        shape = Shape();
        shown = shape.Length > 0 ? Selection.Active : null;
        if (shown is null)
        {
            root.Add(new HelpBox(EditorWords.Of("inspector.empty"), HelpBoxMessageType.Info));
            return;
        }
        root.Add(Head(shown));
        root.Add(new LayerRow(shown));
        foreach (var component in shown.Components) root.Add(Card(shown, component));
        if (shown.Components.Contains("MeshRenderer")) root.Add(new ObjectMaterials(shown));
        root.Add(new AddComponentPanel(shown));
        Reveal();
    }

    /// <summary>Галочка «включён» и имя, как вверху «Свойств» в Unity.</summary>
    private static VisualElement Head(SceneObject target)
    {
        var row = new Row();
        row.AddToClassList("pg-head");
        var on = new Toggle { value = target.Active };
        on.RegisterValueChangedCallback(e => target.Active = e.newValue);
        var name = new TextField { value = target.Name };
        name.style.flexGrow = 1;
        name.RegisterValueChangedCallback(e => target.Name = e.newValue);
        row.Add(on);
        row.Add(name);
        Bindings.Watch(row, () =>                       // переименовали или выключили в другом месте
        {
            on.SetValueWithoutNotify(target.Active);
            name.SetValueWithoutNotify(target.Name);
        });
        return row;
    }

    /// <summary>Карточка компонента: раскрывашка с его полями; заголовок поля (header) — своя раскрывашка внутри.</summary>
    private VisualElement Card(SceneObject target, string component)
    {
        var shell = new ComponentCard(target, component);
        var card = shell.Fields;
        if (!Schema.Components.TryGetValue(component, out var fields))
        {
            card.Add(new Label(EditorWords.Of("inspector.no_schema")));
            return shell;
        }
        VisualElement into = card;
        var custom = CustomCards.For(component);
        if (custom is not null) card.Add(custom.Top(target));
        foreach (var field in fields)
        {
            if (field.Kind == "hidden" || custom?.Replaces(field.Name) == true) continue;
            if (field.Kind == "header")
            {
                var section = new Foldout { text = Schema.Label(field.Name) };
                section.AddToClassList("pg-section");
                card.Add(section);
                into = section;
                rows.Add((section, field, component));
                continue;
            }
            var element = FieldMakers.For(field.Kind).Make(field, FieldSlot.Of(target, component, field.Name));
            if (field.Tip.Length > 0) element.tooltip = field.Tip;
            into.Add(element);
            rows.Add((element, field, component));
        }
        return shell;
    }

    /// <summary>Спрятать поля, которые сейчас не нужны (when / unless).</summary>
    private void Reveal()
    {
        if (shown is null) return;
        JsonElement values;
        try
        {
            values = shown.ComponentValues;
        }
        catch (Exception e) when (e is EditorException or InvalidOperationException or KeyNotFoundException)
        {
            return;
        }
        foreach (var (element, field, component) in rows)
        {
            bool visible = field.Visible(name => values.TryGetProperty(component, out var c) && c.TryGetProperty(name, out var v) ? v : null);
            element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
