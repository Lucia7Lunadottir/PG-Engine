using System.Globalization;
using PG.Pages;

namespace PG.UIElements;

/// <summary>Элемент с текстом: Label, Button.</summary>
public abstract class TextElement : VisualElement
{
    protected TextElement(UiElement node) : base(node) { }

    public virtual string text { get => Node.Text; set => Node.Text = value ?? ""; }
}

public class Label : TextElement
{
    public Label() : this("") { }

    public Label(string text) : base(new UiElement("p"))
    {
        AddToClassList("unity-label");
        this.text = text;
    }

    internal Label(UiElement node) : base(node) { }
}

/// <summary>Кнопка: <c>new Button(Play) { text = "Играть" }</c>, <c>button.clicked += Play</c>.</summary>
public class Button : TextElement
{
    public Button() : this((Action?)null) { }

    public Button(Action? clickEvent) : base(new UiElement("button"))
    {
        AddToClassList("unity-button");
        if (clickEvent is not null) clicked += clickEvent;
    }

    internal Button(UiElement node) : base(node) { }

    public event Action? clicked
    {
        add => Node.Clicked += value;
        remove => Node.Clicked -= value;
    }
}

/// <summary>
/// Поле с подписью, как BaseField: подпись и само поле в ряд. Значение живёт в поле страницы (input, select),
/// поэтому мышь, клавиатура и геймпад работают как на страницах HTML.
/// </summary>
public abstract class BaseField<T> : VisualElement, INotifyValueChanged<T>, IMixedValue
{
    private readonly Label? title;
    private T last;

    /// <summary>Само поле: input или select.</summary>
    protected UiElement Field { get; }

    protected override UiElement InputNode => Field;

    /// <summary>Новое поле с подписью.</summary>
    protected BaseField(string? label, UiElement field) : base(new UiElement("div"))
    {
        AddToClassList("unity-base-field");
        style.flexDirection = FlexDirection.Row;
        style.alignItems = Align.Center;
        if (!string.IsNullOrEmpty(label))
        {
            title = new Label(label);
            title.AddToClassList("unity-base-field__label");
            title.style.minWidth = 120;
            Node.Add(title.Node);
        }
        Field = field;
        field.Owner = this;                     // поиск внутри находит само поле, а не его кусок
        field.SetClass("unity-base-field__input", true);
        Node.Add(field);
        last = default!;
        Listen();
    }

    /// <summary>Обёртка поля со страницы: подписи нет, поле — сам узел.</summary>
    protected BaseField(UiElement field, bool wrap) : base(field)
    {
        Field = field;
        last = default!;
        Listen();
    }

    private void Listen()
    {
        last = Read();
        Field.Changed += _ =>
        {
            var now = Read();
            var before = last;
            last = now;
            if (!EqualityComparer<T>.Default.Equals(before, now))
                Send(new ChangeEvent<T> { previousValue = before, newValue = now });
        };
    }

    public string label
    {
        get => title?.text ?? "";
        set { if (title is not null) title.text = value; }
    }

    /// <summary>Подпись поля, как labelElement: её можно сузить или покрасить. null — подписи нет.</summary>
    public Label? labelElement => title;

    /// <summary>У выделенных объектов значения разные: поле показывает «—», а не одно из них.</summary>
    public bool showMixedValue
    {
        get => Field.Attributes.ContainsKey("mixed");
        set
        {
            if (value) Field.Set("mixed", "");
            else Field.Unset("mixed");
        }
    }

    public T value
    {
        get => Read();
        set
        {
            var before = Read();
            if (EqualityComparer<T>.Default.Equals(before, value)) return;
            SetValueWithoutNotify(value);
            Send(new ChangeEvent<T> { previousValue = before, newValue = Read() });
        }
    }

    public void SetValueWithoutNotify(T newValue)
    {
        Write(newValue);
        last = Read();
    }

    public override void SetEnabled(bool on)
    {
        base.SetEnabled(on);
        if (on) Field.Unset("disabled");
        else Field.Set("disabled", "");
    }

    protected abstract T Read();

    protected abstract void Write(T value);

    protected static float Number(UiElement e, string name, float usual) =>
        float.TryParse(e.Get(name), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : usual;

    protected static string Text(float v) => v.ToString("0.####", CultureInfo.InvariantCulture);
}

public class Toggle : BaseField<bool>
{
    public Toggle() : this((string?)null) { }

    public Toggle(string? label) : base(label, Checkbox())
    {
        AddToClassList("unity-toggle");
        labelElement?.RegisterCallback<ClickEvent>(_ =>                // щелчок по подписи переключает
        {
            if (!enabledSelf) return;
            bool mixed = showMixedValue;
            showMixedValue = false;
            value = mixed || !value;                    // «—» у галочки: щелчок ставит её всем
        });
    }

    internal Toggle(UiElement node) : base(node, true) { }

    private static UiElement Checkbox()
    {
        var box = new UiElement("input");
        box.Set("type", "checkbox");
        box.SetClass("pg-checkbox", true);
        return box;
    }

    protected override bool Read() => Field.Attributes.ContainsKey("checked");

    protected override void Write(bool on)
    {
        if (on) Field.Set("checked", "");
        else Field.Unset("checked");
    }
}

/// <summary>Ползунок: <c>new Slider("Громкость", 0, 1)</c>.</summary>
public class Slider : BaseField<float>
{
    public Slider() : this(null, 0, 10) { }

    public Slider(string? label, float start = 0, float end = 10) : base(label, Range(start, end, false)) => AddToClassList("unity-slider");

    internal Slider(UiElement node) : base(node, true) { }

    internal static UiElement Range(float low, float high, bool whole)
    {
        var range = new UiElement("input");
        range.Set("type", "range");
        range.SetClass("pg-range", true);
        range.Set("min", Text(low));
        range.Set("max", Text(high));
        range.Set("step", whole ? "1" : "0");
        range.Set("value", Text(low));
        return range;
    }

    public float lowValue { get => Number(Field, "min", 0); set => Field.Set("min", Text(value)); }
    public float highValue { get => Number(Field, "max", 100); set => Field.Set("max", Text(value)); }

    private FloatField? input;

    /// <summary>Число рядом с полоской: его можно вписать, а полоска показывает его же.</summary>
    public bool showInputField
    {
        get => input is not null;
        set
        {
            if (value == (input is not null)) return;
            if (!value)
            {
                Remove(input!);
                input = null;
                return;
            }
            input = new FloatField();
            input.AddToClassList("unity-slider__input");
            input.SetValueWithoutNotify(Read());
            input.RegisterValueChangedCallback(e => this.value = e.newValue);
            Field.Changed += _ => input?.SetValueWithoutNotify(Read());
            Add(input);
        }
    }

    protected override float Read() => Number(Field, "value", lowValue);

    protected override void Write(float v)
    {
        Field.Set("value", Text(Math.Clamp(v, Math.Min(lowValue, highValue), Math.Max(lowValue, highValue))));
        input?.SetValueWithoutNotify(Read());
    }
}

public class SliderInt : BaseField<int>
{
    public SliderInt() : this(null, 0, 10) { }

    public SliderInt(string? label, int start = 0, int end = 10) : base(label, Slider.Range(start, end, true)) => AddToClassList("unity-slider-int");

    public int lowValue { get => (int)Number(Field, "min", 0); set => Field.Set("min", Text(value)); }
    public int highValue { get => (int)Number(Field, "max", 100); set => Field.Set("max", Text(value)); }

    private IntegerField? input;

    /// <summary>Число рядом с полоской.</summary>
    public bool showInputField
    {
        get => input is not null;
        set
        {
            if (value == (input is not null)) return;
            if (!value)
            {
                Remove(input!);
                input = null;
                return;
            }
            input = new IntegerField();
            input.AddToClassList("unity-slider__input");
            input.SetValueWithoutNotify(Read());
            input.RegisterValueChangedCallback(e => this.value = e.newValue);
            Field.Changed += _ => input?.SetValueWithoutNotify(Read());
            Add(input);
        }
    }

    protected override int Read() => (int)MathF.Round(Number(Field, "value", lowValue));

    protected override void Write(int v)
    {
        Field.Set("value", Text(Math.Clamp(v, Math.Min(lowValue, highValue), Math.Max(lowValue, highValue))));
        input?.SetValueWithoutNotify(Read());
    }
}

/// <summary>Поле ввода текста.</summary>
public class TextField : BaseField<string>
{
    public TextField() : this((string?)null) { }

    public TextField(string? label) : base(label, new UiElement("input")) => AddToClassList("unity-text-field");

    internal TextField(UiElement node) : base(node, true) { }

    public bool isPasswordField { get => Field.Get("type") == "password"; set => Field.Set("type", value ? "password" : "text"); }

    public int maxLength { get => (int)Number(Field, "maxlength", -1); set => Field.Set("maxlength", value.ToString(CultureInfo.InvariantCulture)); }

    /// <summary>
    /// Несколько строк: Enter — новая строка, длинная строка переносится по ширине поля, вверх и вниз — по строкам.
    /// Высоту поля задаёт стиль. Закончить ввод — Escape или щелчок мимо.
    /// </summary>
    public bool multiline
    {
        get => Field.Attributes.ContainsKey("multiline");
        set
        {
            if (value) Field.Set("multiline", "");
            else Field.Unset("multiline");
            Field.SetClass("pg-multiline", value);      // высота в несколько строк; свою задают стилем
        }
    }

    /// <summary>Серый текст, пока поле пустое.</summary>
    public string placeholder { get => Field.Get("placeholder"); set => Field.Set("placeholder", value ?? ""); }

    protected override string Read() => Field.Get("value");

    protected override void Write(string v) => Field.Set("value", v ?? "");
}

/// <summary>
/// Список: <c>new DropdownField("Язык", ["Русский", "English"], 0)</c>. Щелчок мышью раскрывает строки
/// (длинный список — с поиском), на геймпаде листается влево и вправо. Подписи вместо значений —
/// <see cref="formatListItemCallback"/>.
/// </summary>
public class DropdownField : BaseField<string>
{
    private Func<string, string>? format;

    public DropdownField() : this(null, [], -1) { }

    public DropdownField(string? label, List<string> choices, int defaultIndex = 0) : base(label, new UiElement("select"))
    {
        AddToClassList("unity-dropdown-field");
        Field.Set("dropdown", "");
        this.choices = choices;
        if (defaultIndex >= 0 && defaultIndex < choices.Count) SetValueWithoutNotify(choices[defaultIndex]);
    }

    /// <summary>&lt;select&gt; из HTML-страницы игры: листается, а не раскрывается.</summary>
    internal DropdownField(UiElement node) : base(node, true) { }

    public List<string> choices
    {
        get => [.. Field.Get("options").Split('\n', StringSplitOptions.RemoveEmptyEntries)];
        set
        {
            Field.Set("options", string.Join("\n", value));
            Relabel();
        }
    }

    /// <summary>Как показать значение в списке и в поле: <c>clip.formatListItemCallback = path => Path.GetFileNameWithoutExtension(path);</c></summary>
    public Func<string, string>? formatListItemCallback
    {
        get => format;
        set
        {
            format = value;
            Relabel();
        }
    }

    /// <summary>Подпись выбранного значения: та же, что у строк списка.</summary>
    public Func<string, string>? formatSelectedValueCallback
    {
        get => format;
        set => formatListItemCallback = value;
    }

    private void Relabel()
    {
        if (format is null) Field.Unset("labels");
        else Field.Set("labels", string.Join("\n", Field.Get("options").Split('\n').Select(v => format(v).Replace('\n', ' '))));
    }

    public int index
    {
        get => choices.IndexOf(value);
        set { if (value >= 0 && value < choices.Count) this.value = choices[value]; }
    }

    protected override string Read() => Field.Get("value");

    protected override void Write(string v) => Field.Set("value", v ?? "");
}

/// <summary>Полоска. Значение от lowValue до highValue (по умолчанию 0…100).</summary>
public class ProgressBar : VisualElement
{
    public ProgressBar() : base(new UiElement("progress")) => AddToClassList("unity-progress-bar");

    internal ProgressBar(UiElement node) : base(node) { }

    public float lowValue { get; set; }
    public float highValue { get; set; } = 100;

    public float value
    {
        get => lowValue + Part * (highValue - lowValue);
        set => Node.Set("value", (Math.Clamp((value - lowValue) / Math.Max(1e-6f, highValue - lowValue), 0, 1)).ToString("0.####", CultureInfo.InvariantCulture));
    }

    public string title { get => Node.Text; set => Node.Text = value ?? ""; }

    private float Part => float.TryParse(Node.Get("value"), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 0;
}

/// <summary>
/// Готовая картинка: список рисования другой страницы, показанный как есть (холст игры в окне редактора).
/// Двигать и увеличивать — стилем transform у самого элемента или у его родителя.
/// </summary>
public class PictureElement : VisualElement
{
    public PictureElement() : base(new UiElement("div")) => AddToClassList("pg-picture");

    /// <summary>Показать список рисования; места в нём — от левого верхнего угла элемента.</summary>
    public void Show(IReadOnlyList<PG.Pages.UiDraw> draws)
    {
        Node.Picture = draws;
        Node.Touch();
    }
}

/// <summary>Картинка: путь к файлу в проекте.</summary>
public class Image : VisualElement
{
    public Image() : base(new UiElement("img")) => AddToClassList("unity-image");

    internal Image(UiElement node) : base(node) { }

    public string source { get => Node.Get("src"); set => Node.Set("src", value ?? ""); }
}

/// <summary>Прокрутка: дети кладутся внутрь, лишнее листается колесом и геймпадом.</summary>
public class ScrollView : VisualElement
{
    private readonly VisualElement content = new();

    public ScrollView() : base(new UiElement("div"))
    {
        AddToClassList("unity-scroll-view");
        style.overflow = Overflow.Hidden;
        Node.SetStyle("overflow", "auto");
        content.AddToClassList("unity-scroll-view__content-container");
        Node.Add(content.Node);
    }

    public override VisualElement contentContainer => content;

    public float scrollOffset { get => Node.Scroll; set => Node.ScrollTo(value); }
}

/// <summary>Раскрывашка: заголовок-кнопка и то, что под ним.</summary>
public class Foldout : VisualElement
{
    private readonly Button header = new();
    private readonly VisualElement content = new();
    private bool open = true;

    public Foldout() : base(new UiElement("div"))
    {
        AddToClassList("unity-foldout");
        style.flexDirection = FlexDirection.Column;             // заголовок сверху, содержимое под ним
        header.AddToClassList("unity-foldout__toggle");
        header.clicked += () => value = !value;
        content.AddToClassList("unity-foldout__content");
        Node.Add(header.Node);
        Node.Add(content.Node);
        Show();
    }

    public override VisualElement contentContainer => content;

    public string text { get => title; set { title = value ?? ""; Show(); } }

    private string title = "";

    public bool value
    {
        get => open;
        set
        {
            if (open == value) return;
            open = value;
            Show();
            Send(new ChangeEvent<bool> { previousValue = !value, newValue = value });
        }
    }

    private void Show()
    {
        header.text = (open ? "▾ " : "▸ ") + title;
        content.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
    }
}

public enum HelpBoxMessageType { None, Info, Warning, Error }

/// <summary>Подсказка в рамке.</summary>
public class HelpBox : Label
{
    public HelpBox() : this("", HelpBoxMessageType.None) { }

    public HelpBox(string text, HelpBoxMessageType messageType) : base(text)
    {
        RemoveFromClassList("unity-label");
        AddToClassList("unity-help-box");
        this.messageType = messageType;
    }

    public HelpBoxMessageType messageType { get; set; }
}
