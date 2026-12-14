using PG.UIElements;

namespace PG.Editor.Animation;

/// <summary>Строка дерева: что можно двигать. Parts — другие дорожки той же кости («Сдвиг», «Место», «Размер»).</summary>
public sealed record TargetItem(string Kind, string Target, string Title, string Tip, IReadOnlyList<(string Kind, string Title)> Parts);

/// <summary>Группа дерева: «Объект», «Поля», «Кости», «Кости из .anim», «Мимика».</summary>
public sealed record TargetGroup(string Key, string Title, bool Open, IReadOnlyList<TargetItem> Items);

/// <summary>
/// Слева в окне «Анимация»: дерево того, что можно двигать, — сам объект и его дети, поля компонентов, кости, мимика.
/// Щелчок по строке выбирает дорожку (вид и цель); стрелка раскрывает группу или кость.
/// У кости: щелчок по ней — поворот, внутри — «Сдвиг»; у кости из .anim внутри — «Место» и «Размер».
/// </summary>
public sealed class AnimTargets : ScrollView
{
    private const float Indent = 16;

    private readonly HashSet<string> opened = [];
    private readonly HashSet<string> known = [];
    private IReadOnlyList<TargetGroup> groups = [];
    private (string Kind, string Target)? chosen;

    public AnimTargets()
    {
        AddToClassList("an-tree");
    }

    /// <summary>Выбрали строку: вид дорожки и цель.</summary>
    public event Action<string, string>? Picked;

    /// <summary>Что сейчас показано (для тестов).</summary>
    public IReadOnlyList<TargetGroup> Groups => groups;

    /// <summary>Показать дерево. Раскрытое остаётся раскрытым; новая группа раскрыта, если так сказал редактор.</summary>
    public void Show(IReadOnlyList<TargetGroup> shown, (string Kind, string Target)? target)
    {
        groups = shown;
        chosen = target;
        foreach (var group in shown)
            if (known.Add(group.Key) && group.Open) opened.Add(group.Key);
        Redraw();
    }

    private void Redraw()
    {
        Clear();
        foreach (var group in groups)
        {
            bool open = opened.Contains(group.Key);
            Add(Line(0, group.Title, arrow: open ? "▾" : "▸", "an-tree-group", () => Toggle(group.Key)));
            if (!open) continue;
            foreach (var item in group.Items) Item(item);
        }
    }

    private void Item(TargetItem item)
    {
        string key = $"{item.Kind}|{item.Target}";
        bool open = opened.Contains(key);
        string? arrow = item.Parts.Count == 0 ? null : open ? "▾" : "▸";
        var row = Line(1, item.Title, arrow, Marked(item.Kind, item.Target), () => Picked?.Invoke(item.Kind, item.Target), () => Toggle(key));
        if (item.Tip.Length > 0) row.tooltip = item.Tip;
        Add(row);
        if (!open) return;
        foreach (var (kind, title) in item.Parts)
            Add(Line(2, title, null, Marked(kind, item.Target), () => Picked?.Invoke(kind, item.Target)));
    }

    private string Marked(string kind, string target) => chosen == (kind, target) ? "an-tree-on" : "";

    private void Toggle(string key)
    {
        if (!opened.Remove(key)) opened.Add(key);
        Redraw();
    }

    /// <summary>Строка дерева: отступ, стрелка (если есть что раскрывать) и название. onArrow — щелчок по стрелке.</summary>
    private static Row Line(int level, string title, string? arrow, string classes, Action onClick, Action? onArrow = null)
    {
        var row = new Row();
        row.AddToClassList("an-tree-row");
        foreach (var mark in classes.Split(' ', StringSplitOptions.RemoveEmptyEntries)) row.AddToClassList(mark);
        row.style.paddingLeft = 6 + level * Indent;
        var sign = new Label(arrow ?? "");
        sign.AddToClassList("an-tree-arrow");
        bool onSign = false;                        // щелчок доходит и до стрелки, и до строки: стрелка только раскрывает
        if (onArrow is not null && arrow is not null) sign.RegisterCallback<ClickEvent>(_ => onSign = true);
        row.Add(sign);
        var name = new Label(title);
        name.AddToClassList("an-tree-name");
        row.Add(name);
        row.RegisterCallback<ClickEvent>(_ =>
        {
            if (onSign) onArrow!();
            else onClick();
            onSign = false;
        });
        return row;
    }
}
