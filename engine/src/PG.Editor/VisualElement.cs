using System.Text.Json;

namespace PG.Editor;

public enum FlexDirection { Column, Row }

public enum DisplayStyle { Flex, None }

/// <summary>Вид элемента, как style в UI Toolkit. Незаданное остаётся от темы редактора.</summary>
public sealed class Style
{
    private readonly VisualElement owner;
    internal readonly Dictionary<string, object> Values = [];

    internal Style(VisualElement owner) => this.owner = owner;

    /// <summary>Дети столбиком или в ряд.</summary>
    public FlexDirection flexDirection { set => Put("direction", value.ToString()); }

    /// <summary>None — спрятать элемент.</summary>
    public DisplayStyle display { set => Put("hidden", value == DisplayStyle.None); }

    /// <summary>Сколько свободного места забирать в ряду: 0 — ровно по содержимому.</summary>
    public float flexGrow { set => Put("grow", value); }

    public string backgroundColor { set => Put("background", value); }
    public string color { set => Put("color", value); }
    public float fontSize { set => Put("font", value); }
    public bool bold { set => Put("bold", value); }
    public float width { set => Put("width", value); }
    public float height { set => Put("height", value); }
    public float borderRadius { set => Put("radius", value); }
    public float padding { set => Put("padding", value); }

    private void Put(string name, object value)
    {
        Values[name] = value;
        owner.MarkDirty();
    }
}

/// <summary>Кирпичик окна. Меняй его свойства когда угодно: на экране обновится само.</summary>
public class VisualElement
{
    private static int last;
    private readonly List<VisualElement> children = [];
    private bool enabled = true;
    private string hint = "";

    public VisualElement() => style = new Style(this);

    internal int Id { get; } = ++last;
    internal virtual string Kind => "box";

    /// <summary>Имя, по которому элемент находит <see cref="Q{T}"/>.</summary>
    public string name { get; set; } = "";

    public Style style { get; }
    public VisualElement? parent { get; private set; }
    public int childCount => children.Count;
    public IEnumerable<VisualElement> Children() => children;

    public bool enabledSelf => enabled;

    public string tooltip
    {
        get => hint;
        set => Change(ref hint, value ?? "");
    }

    public void SetEnabled(bool value) => Change(ref enabled, value);

    // --- дерево --------------------------------------------------------------------------
    public void Add(VisualElement child) => Insert(children.Count, child);

    public void Insert(int index, VisualElement child)
    {
        for (var up = this; up is not null; up = up.parent)
            if (up == child) throw new ArgumentException("Элемент нельзя положить внутрь него самого");
        child.RemoveFromHierarchy();
        child.parent = this;
        children.Insert(Math.Min(index, children.Count), child);
        MarkDirty();
    }

    public void Remove(VisualElement child)
    {
        if (!children.Remove(child)) return;
        MarkDirty();
        child.parent = null;
    }

    public void RemoveFromHierarchy() => parent?.Remove(this);

    public void Clear()
    {
        foreach (var child in children) child.parent = null;
        children.Clear();
        MarkDirty();
    }

    /// <summary>Первый элемент внутри с этим типом и именем: <c>root.Q&lt;Button&gt;("create")</c>.</summary>
    public T? Q<T>(string? name = null) where T : VisualElement => Query<T>(name).FirstOrDefault();

    public IEnumerable<T> Query<T>(string? name = null) where T : VisualElement =>
        All().OfType<T>().Where(e => name is null || e.name == name);

    internal IEnumerable<VisualElement> All()
    {
        foreach (var child in children.ToArray())
        {
            yield return child;
            foreach (var deeper in child.All()) yield return deeper;
        }
    }

    // --- разговор с редактором ------------------------------------------------------------------
    internal bool Dirty { get; set; } = true;

    /// <summary>Что-то изменилось: после этого события окно перерисуется.</summary>
    internal void MarkDirty()
    {
        var root = this;
        while (root.parent is not null) root = root.parent;
        root.Dirty = true;
    }

    private protected void Change<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        MarkDirty();
    }

    /// <summary>Человек что-то сделал с элементом.</summary>
    internal virtual void Receive(JsonElement value) { }

    /// <summary>Редактор поменял сцену: связанные поля перечитывают своё значение.</summary>
    internal virtual void Refresh() { }

    internal virtual void Describe(Dictionary<string, object?> about) { }

    internal Dictionary<string, object?> ToTree()
    {
        var about = new Dictionary<string, object?>
        {
            ["id"] = Id, ["kind"] = Kind, ["enabled"] = enabled, ["tip"] = hint, ["style"] = style.Values, ["children"] = children.Select(c => c.ToTree()).ToArray(),
        };
        Describe(about);
        return about;
    }
}

/// <summary>Надпись.</summary>
public class Label(string text = "") : VisualElement
{
    private string shown = text;

    internal override string Kind => "label";
    public string text { get => shown; set => Change(ref shown, value ?? ""); }
    internal override void Describe(Dictionary<string, object?> about) => about["label"] = shown;
}

/// <summary>Подсказка в рамке.</summary>
public sealed class HelpBox(string text = "") : Label(text)
{
    internal override string Kind => "help";
}

/// <summary>Черта.</summary>
public sealed class Separator : VisualElement
{
    internal override string Kind => "separator";
}

/// <summary>Дети в ряд. То же, что VisualElement с flexDirection = Row.</summary>
public sealed class Row : VisualElement
{
    public Row() => style.flexDirection = FlexDirection.Row;
}

/// <summary>Кнопка: <c>button.clicked += Create;</c></summary>
public sealed class Button : VisualElement
{
    private string shown = "";

    public Button() { }

    public Button(Action onClick) => clicked += onClick;

    public event Action? clicked;

    internal override string Kind => "button";
    public string text { get => shown; set => Change(ref shown, value ?? ""); }
    internal override void Describe(Dictionary<string, object?> about) => about["label"] = shown;
    internal override void Receive(JsonElement value) => clicked?.Invoke();
}

/// <summary>Полоска от 0 до 1.</summary>
public sealed class ProgressBar : VisualElement
{
    private string shown = "";
    private float part;

    internal override string Kind => "progress";
    public string title { get => shown; set => Change(ref shown, value ?? ""); }
    public float value { get => part; set => Change(ref part, Math.Clamp(value, 0, 1)); }
    internal override void Describe(Dictionary<string, object?> about) => (about["label"], about["value"]) = (shown, part);
}
