using System.Numerics;

namespace PG.Pages;

/// <summary>Прямоугольник на экране, в точках.</summary>
public readonly record struct UiBox(float X, float Y, float Width, float Height)
{
    public float Right => X + Width;
    public float Bottom => Y + Height;

    public bool Has(Vector2 at) => at.X >= X && at.X < Right && at.Y >= Y && at.Y < Bottom;

    public UiBox Inside(UiEdges e) => new(X + e.Left, Y + e.Top, Math.Max(0, Width - e.Left - e.Right), Math.Max(0, Height - e.Top - e.Bottom));

    public UiBox Cut(UiBox by)
    {
        float x = Math.Max(X, by.X), y = Math.Max(Y, by.Y);
        return new(x, y, Math.Max(0, Math.Min(Right, by.Right) - x), Math.Max(0, Math.Min(Bottom, by.Bottom) - y));
    }
}

public readonly record struct UiEdges(float Left, float Top, float Right, float Bottom)
{
    public float Across => Left + Right;
    public float Down => Top + Bottom;
}

/// <summary>Где элемент в тексте HTML: начало тега, конец открывающего, начало закрывающего, конец. Меньше нуля — в тексте его нет.</summary>
public readonly record struct UiSource(int Start, int Open, int Close, int End)
{
    public static readonly UiSource None = new(-1, -1, -1, -1);
}

/// <summary>Элемент страницы: тег, имя, классы, текст, дети. Живёт, пока открыта страница; код игры меняет его на ходу.</summary>
public sealed class UiElement(string tag)
{
    private readonly List<UiElement> children = [];
    private readonly HashSet<string> classes = [];
    private readonly Dictionary<string, string> attributes = [];
    private string text = "";

    public string Tag => tag;
    public string Id { get; set; } = "";
    public UiElement? Parent { get; private set; }
    public UiSource Source { get; internal set; } = UiSource.None;
    internal UiSource TextSource { get; set; } = UiSource.None;
    public IReadOnlyList<UiElement> Children => children;
    public IReadOnlyCollection<string> Classes => classes;
    public IReadOnlyDictionary<string, string> Attributes => attributes;

    /// <summary>Свой стиль: из style="…" и из кода. Главнее файла CSS.</summary>
    public Dictionary<string, string> Own { get; } = [];

    public string Text
    {
        get => text;
        set
        {
            if (text == value) return;
            text = value;
            Touch();
        }
    }

    /// <summary>
    /// Готовая картинка внутри элемента: список рисования чужой страницы (холст игры в дизайнере). Места в нём — от левого
    /// верхнего угла элемента; увеличение и сдвиг элемента (transform) действуют и на неё. null — картинки нет.
    /// </summary>
    public IReadOnlyList<UiDraw>? Picture { get; set; }

    /// <summary>Мышь над ним. Меняется — событие HoverChanged (PointerEnterEvent и PointerLeaveEvent у VisualElement).</summary>
    public bool Hovered
    {
        get => hovered;
        internal set
        {
            if (hovered == value) return;
            hovered = value;
            HoverChanged?.Invoke(value);
        }
    }

    private bool hovered;

    public event Action<bool>? HoverChanged;

    /// <summary>Обёртка UI Toolkit (PG.UIElements.VisualElement) этого узла; null — её ещё не спрашивали.</summary>
    public object? Owner { get; set; }
    public bool Pressed { get; internal set; }

    /// <summary>Выбран с геймпада или клавиатуры; в поле ввода — в него печатают.</summary>
    public bool Focused { get; internal set; }
    public bool Disabled => attributes.ContainsKey("disabled");

    /// <summary>Нажали и отпустили на этом элементе.</summary>
    public event Action? Clicked;

    /// <summary>
    /// Мышь: "down", "move", "up", "context" (правая кнопка) и где она на странице. Нажали на элементе — до отпускания он получает и движения,
    /// даже если мышь ушла с него (перетаскивание точки на кривой). Всплывает к родителям.
    /// </summary>
    public event Action<string, System.Numerics.Vector2>? Pointer;

    internal void Point(string kind, System.Numerics.Vector2 at) => Pointer?.Invoke(kind, at);

    /// <summary>Колесо мыши над элементом: сколько щелчков (вверх — больше нуля) и где мышь на странице.</summary>
    public event Action<float, System.Numerics.Vector2>? Wheeled;

    /// <summary>true — элемент слушает колесо и получил его: страница под ним от этого не прокручивается.</summary>
    internal bool Wheel(float notches, System.Numerics.Vector2 at)
    {
        if (Wheeled is null) return false;
        Wheeled(notches, at);
        return true;
    }

    /// <summary>Клавиша, пока мышь над элементом и в поле ввода не печатают: имя («Delete», «Left») или буква («s»).</summary>
    public event Action<string>? KeyPressed;

    /// <summary>true — элемент слушает клавиши и получил эту.</summary>
    internal bool Press(string key)
    {
        if (KeyPressed is null) return false;
        KeyPressed(key);
        return true;
    }

    /// <summary>Из поля ввода ушли: «Enter», «Escape» или пусто — щёлкнули в другое место.</summary>
    public event Action<string>? FocusLost;

    internal void LoseFocus(string why) => FocusLost?.Invoke(why);

    /// <summary>Раскладка дала элементу другой размер (PG.UIElements: GeometryChangedEvent). Слушают те, кто рисует себя по своей ширине.</summary>
    public event Action? Resized;

    private (float Width, float Height) seenSize = (-1, -1);

    /// <summary>После раскладки: сказать слушателю, если размер другой. true — сказали (он мог перестроить детей).</summary>
    internal bool TellResized()
    {
        if (Resized is null || (Box.Width, Box.Height) == seenSize) return false;
        seenSize = (Box.Width, Box.Height);
        Resized.Invoke();
        return true;
    }

    /// <summary>Игрок поменял значение: ползунок, галочку, текст, список. Новое значение — текстом.</summary>
    public event Action<string>? Changed;

    internal void Change(string value) => Changed?.Invoke(value);

    /// <summary>На сколько точек прокручено (overflow: auto).</summary>
    public float Scroll { get; private set; }

    /// <summary>На сколько вообще можно прокрутить.</summary>
    public float Room { get; internal set; }

    public void ScrollTo(float value)
    {
        value = Math.Clamp(value, 0, Room);
        if (value == Scroll) return;
        Scroll = value;
        Touch();
    }

    /// <summary>Место на холсте; null — элемент страницы HTML.</summary>
    public UiRect? Rect { get; set; }

    /// <summary>Холст: посчитать вид заново. Зовётся, когда что-то изменилось.</summary>
    public Func<UiElement, UiStyle>? Restyle { get; set; }

    /// <summary>Каким элемент станет, когда закончится плавный переход.</summary>
    internal UiStyle Target { get; set; } = UiStyle.Usual;

    /// <summary>Каким его видно сейчас, посреди перехода.</summary>
    internal UiStyle? Seen { get; set; }

    /// <summary>Что сказано о нём в CSS: имя свойства — значение.</summary>
    public IReadOnlyDictionary<string, string> Values { get; internal set; } = new Dictionary<string, string>();

    /// <summary>Где палочка в поле ввода: после скольких букв.</summary>
    internal int Caret { get; set; }

    /// <summary>content из CSS. Не трогает Revision: это часть подсчёта стилей.</summary>
    internal void SetContent(string content)
    {
        if (content.Length >= 2 && content[0] is '"' or '\'') content = content[1..^1];
        text = content;
    }

    public UiStyle Style { get; internal set; } = UiStyle.Usual;

    /// <summary>Где элемент на экране.</summary>
    public UiBox Box { get; internal set; }

    internal int Revision { get; private set; }

    /// <summary>Что-то изменилось: страницу надо разложить заново.</summary>
    public void Touch()
    {
        for (var e = this; e is not null; e = e.Parent) e.Revision++;
    }

    internal void Click() => Clicked?.Invoke();

    public void Add(UiElement child)
    {
        child.Parent?.Remove(child);
        child.Parent = this;
        children.Add(child);
        Touch();
    }

    public void Remove(UiElement child)
    {
        if (!children.Remove(child)) return;
        child.Parent = null;
        Touch();
    }

    public void Clear()
    {
        foreach (var child in children) child.Parent = null;
        children.Clear();
        Touch();
    }

    public bool HasClass(string name) => classes.Contains(name);

    /// <summary>Добавить или убрать класс: так включают стили из CSS.</summary>
    public void SetClass(string name, bool on)
    {
        if (on ? classes.Add(name) : classes.Remove(name)) Touch();
    }

    public string Get(string attribute) => attributes.GetValueOrDefault(attribute, "");

    public void Set(string attribute, string value)
    {
        if (attributes.GetValueOrDefault(attribute) == value) return;
        attributes[attribute] = value;
        Touch();
    }

    /// <summary>Поменять стиль из кода: <c>bar.SetStyle("width", "50%")</c>.</summary>
    public void SetStyle(string property, string value)
    {
        if (Own.GetValueOrDefault(property) == value) return;
        Own[property] = value;
        Touch();
    }

    public void Unset(string attribute)
    {
        if (attributes.Remove(attribute)) Touch();
    }

    /// <summary>Заменить всех детей разом; те же самые — ничего не делает.</summary>
    public void SetChildren(IReadOnlyList<UiElement> list)
    {
        if (children.SequenceEqual(list)) return;
        foreach (var child in children) child.Parent = null;
        children.Clear();
        foreach (var child in list)
        {
            child.Parent?.children.Remove(child);
            child.Parent = this;
            children.Add(child);
        }
        Touch();
    }

    internal void Insert(int at, UiElement child)
    {
        child.Parent = this;
        children.Insert(at, child);
        Touch();
    }

    public void RemoveStyle(string property)
    {
        if (Own.Remove(property)) Touch();
    }

    public IEnumerable<UiElement> Everyone()
    {
        yield return this;
        foreach (var child in children)
            foreach (var one in child.Everyone()) yield return one;
    }

    public IEnumerable<UiElement> FindAll(string selector) => CssSelector.Parse(selector) is { } s ? Everyone().Where(s.Fits) : [];

    /// <summary>Первый, кто подходит: "#play", ".card", "button".</summary>
    public UiElement? Find(string selector) => CssSelector.Parse(selector) is { } s ? Everyone().FirstOrDefault(s.Fits) : null;
}
