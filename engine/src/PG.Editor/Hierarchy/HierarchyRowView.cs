using PG.UIElements;

namespace PG.Editor.Hierarchy;

/// <summary>
/// Как выглядит строка «Иерархии»: отступ по вложенности, стрелка (если есть что раскрыть), значок, имя.
/// Выключенный объект бледный, копия префаба — цветом акцента, папка — жирная. Цвета — классы hr-… в EditorStyle.
/// </summary>
public static class HierarchyRowView
{
    public static VisualElement Build(ShownRow shown, bool selected, bool pointed)
    {
        var row = new Row();
        row.AddToClassList("hr-row");
        row.EnableInClassList("hr-selected", selected);
        row.EnableInClassList("hr-pointed", pointed);
        row.EnableInClassList("hr-off", !shown.Row.Working);
        row.style.paddingLeft = shown.Depth * HierarchyList.Indent;
        var arrow = new Label(shown.HasChildren ? shown.Open ? "▾" : "▸" : "");
        arrow.AddToClassList("hr-arrow");
        row.Add(arrow);
        if (shown.Row.Icon.Length > 0)
        {
            var icon = new Image { source = shown.Row.Icon };
            icon.AddToClassList("hr-icon");
            row.Add(icon);
        }
        var name = new Label(shown.Row.Name);
        name.AddToClassList("hr-name");
        name.EnableInClassList("hr-folder", shown.Row.Folder);
        name.EnableInClassList("hr-prefab", shown.Row.Prefab);
        name.EnableInClassList("hr-bone", !shown.Row.IsObject);
        row.Add(name);
        return row;
    }

    /// <summary>Вместо имени — поле ввода: печатать можно сразу. done(имя, отменили ли) — когда из поля ушли.</summary>
    public static void Edit(VisualElement row, string name, Action<string, bool> done)
    {
        row.Q<Label>(className: "hr-name")?.RemoveFromHierarchy();
        var field = new TextField { value = name };
        field.AddToClassList("hr-rename");
        field.RegisterCallback<FocusOutEvent>(e => done(field.value, e.cancelled));
        row.Add(field);
        field.Focus();
    }
}
