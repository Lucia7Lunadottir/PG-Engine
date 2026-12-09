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
    private SceneObject? shown;                     // последний выделенный: его значения и видны
    private IReadOnlyList<SceneObject> targets = [];  // все выделенные: правка идёт им всем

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
        var all = Selection.Objects;
        if (all.Count == 0) return "";
        try
        {
            return string.Join(",", all.Select(t => t.Id)) + "|" + string.Join(",", Common(all)) + "|" + Schema.Components.Count;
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
        targets = shape.Length > 0 ? Selection.Objects : [];
        shown = targets.Count > 0 ? targets[^1] : null;
        if (shown is null)
        {
            root.Add(new HelpBox(EditorWords.Of("inspector.empty"), HelpBoxMessageType.Info));
            return;
        }
        root.Add(Head(targets));
        root.Add(new LayerRow(targets));
        foreach (var component in Common(targets)) root.Add(Card(targets, component));
        if (targets.Count == 1 && shown.Components.Contains("MeshRenderer")) root.Add(new ObjectMaterials(shown));    // несколько — материалы могут быть разные
        root.Add(new AddComponentPanel(targets));
        Reveal();
    }

    /// <summary>Компоненты, которые есть у всех выделенных, в порядке последнего — как в Unity.</summary>
    private static IReadOnlyList<string> Common(IReadOnlyList<SceneObject> all)
    {
        var shared = all.Select(t => t.Components.ToHashSet()).Aggregate((a, b) => { a.IntersectWith(b); return a; });
        return [.. all[^1].Components.Where(shared.Contains)];
    }

    /// <summary>Галочка «включён» и имя, как вверху «Свойств» в Unity. Несколько выделенных — «—», где разное; правка — всем.</summary>
    private static VisualElement Head(IReadOnlyList<SceneObject> all)
    {
        var target = all[^1];
        var row = new Row();
        row.AddToClassList("pg-head");
        var on = new Toggle { value = target.Active };
        on.RegisterValueChangedCallback(e => { foreach (var t in all) t.Active = e.newValue; });
        var name = new TextField { value = target.Name };
        name.style.flexGrow = 1;
        name.RegisterValueChangedCallback(e => { foreach (var t in all) t.Name = e.newValue; });
        row.Add(on);
        row.Add(name);
        void Load()                                     // переименовали или выключили в другом месте
        {
            on.SetValueWithoutNotify(target.Active);
            name.SetValueWithoutNotify(target.Name);
            on.showMixedValue = all.Select(t => t.Active).Distinct().Count() > 1;
            name.showMixedValue = all.Select(t => t.Name).Distinct().Count() > 1;
        }
        Load();
        Bindings.Watch(row, Load);
        return row;
    }

    /// <summary>Карточка компонента: раскрывашка с его полями; заголовок поля (header) — своя раскрывашка внутри.</summary>
    private VisualElement Card(IReadOnlyList<SceneObject> all, string component)
    {
        var target = all[^1];
        var shell = new ComponentCard(all, component);
        var card = shell.Fields;
        if (!Schema.Components.TryGetValue(component, out var fields))
        {
            card.Add(new Label(EditorWords.Of("inspector.no_schema")));
            return shell;
        }
        VisualElement into = card;
        var custom = all.Count == 1 ? CustomCards.For(component) : null;      // своя карточка — для одного; нескольким — обычные поля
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
            var element = FieldMakers.For(field.Kind).Make(field, FieldSlot.Of(all, component, field.Name));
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
