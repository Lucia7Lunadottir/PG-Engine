using System.Numerics;
using PG.Core;

namespace PG.UI;

/// <summary>Как кнопка показывает состояние, как Transition у Selectable в Unity.</summary>
public enum ButtonTransition
{
    /// <summary>Цвет картинки умножается на цвет состояния (HoverColor, SelectedColor…).</summary>
    ColorTint,
    /// <summary>Своя картинка на каждое состояние (HoverSprite, SelectedSprite…); нет своей — обычная.</summary>
    SpriteSwap,
    /// <summary>Вид не меняется (свой — анимацией или кодом).</summary>
    None,
    /// <summary>Вид на каждое состояние задаёт ButtonLooks на этой же кнопке: цвет, значок, сдвиг текста — как Animation в Unity.</summary>
    Animation,
}

/// <summary>
/// Кнопка. В «Свойствах» называется Button. Состояния, как у Unity: наведена мышью (Hover), выбрана геймпадом или
/// стрелками (Selected), нажата (Pressed), выключена (Disabled). Соседи для геймпада — NavUp/Down/Left/Right;
/// не заданы — ближайшая кнопка в ту сторону.
/// </summary>
public struct UiButton : IComponent
{
    public bool Interactable;
    public ButtonTransition Transition;
    public Vector3 HoverColor, SelectedColor, PressedColor, DisabledColor;

    /// <summary>Во сколько раз больше под мышью и выбранная с геймпада.</summary>
    public float HoverScale, SelectedScale;

    /// <summary>Сколько секунд меняется вид.</summary>
    public float FadeTime;

    public string HoverSprite, SelectedSprite, PressedSprite, DisabledSprite;

    /// <summary>Звук, когда кнопку подсветили (мышью или геймпадом), и когда нажали. Играет в группе UI.</summary>
    public string HoverSound, ClickSound;

    public ObjectLink NavUp, NavDown, NavLeft, NavRight;

    public GameEvent OnClick;

    internal static UiButton Read(ComponentReader c)
    {
        var hover = c.Color("HoverColor", new(.85f));
        float scale = c.Float("HoverScale", 1);
        return new()
        {
            Interactable = c.Bool("Interactable", true),
            Transition = c.Enum("Transition", ButtonTransition.ColorTint),
            HoverColor = hover,
            SelectedColor = c.Color("SelectedColor", hover),
            PressedColor = c.Color("PressedColor", new(.65f)),
            DisabledColor = c.Color("DisabledColor", new(.5f)),
            HoverScale = scale,
            SelectedScale = c.Float("SelectedScale", scale),
            FadeTime = c.Float("FadeTime", .1f),
            HoverSprite = c.Text("HoverSprite", ""),
            SelectedSprite = c.Text("SelectedSprite", ""),
            PressedSprite = c.Text("PressedSprite", ""),
            DisabledSprite = c.Text("DisabledSprite", ""),
            HoverSound = c.Text("HoverSound", ""), ClickSound = c.Text("ClickSound", ""),
            NavUp = new(c.Text("NavUp", "")),
            NavDown = new(c.Text("NavDown", "")),
            NavLeft = new(c.Text("NavLeft", "")),
            NavRight = new(c.Text("NavRight", "")),
            OnClick = GameEvent.Read(c.Json("OnClick")),
        };
    }
}

/// <summary>
/// Ряд вкладок: его кнопки листаются бамперами (LB/RB, L1/R1, на клавиатуре Q/E). Текущая — последняя нажатая.
/// Свои кнопки — действия вкладки «Управление» в Previous и Next: их можно переназначить, и игроку тоже.
/// </summary>
[AddComponentMenu("interface")]
public struct TabBar : IComponent
{
    /// <summary>Действие «Управления», которое листает влево; пусто — Q и левый бампер.</summary>
    [Kind("input_action")]
    public string Previous;

    /// <summary>Действие «Управления», которое листает вправо; пусто — E и правый бампер.</summary>
    [Kind("input_action")]
    public string Next;

    /// <summary>
    /// Кнопки вкладок по порядку — когда они лежат вперемешку с другими кнопками панели («Назад», ползунки разделов),
    /// а не отдельным рядом. Пусто — все кнопки этого объекта и его детей.
    /// </summary>
    public TabRow[] Tabs;

    /// <summary>Одна вкладка списка <see cref="Tabs"/>.</summary>
    public struct TabRow
    {
        [OnlyWith("Button")]
        public ObjectLink Button;
    }

    internal static TabBar Read(ComponentReader c) => new()
    {
        Previous = c.Text("Previous", ""),
        Next = c.Text("Next", ""),
        Tabs = TabIds(c).Select(id => new TabRow { Button = new(id) }).ToArray(),
    };

    /// <summary>id кнопок из списка Tabs, по порядку; пустые строки пропущены.</summary>
    public static IEnumerable<string> TabIds(ComponentReader c)
    {
        var list = c.Json("Tabs");
        if (list.ValueKind != System.Text.Json.JsonValueKind.Array) yield break;
        foreach (var row in list.EnumerateArray())
            if (new ComponentReader(row).Text("Button", "") is { Length: > 0 } id) yield return id;
    }
}

/// <summary>Ползунок. Fill — что растягивается, Handle — что ездит.</summary>
[AddComponentMenu("interface")]
public struct Slider : IComponent
{
    [Default(0.5f)]
    [Min(-100000f)]
    [Max(100000f)]
    public float Value;

    [Min(-100000f)]
    [Max(100000f)]
    public float Min;

    [Default(1f)]
    [Min(-100000f)]
    [Max(100000f)]
    public float Max;

    /// <summary>Только целые.</summary>
    public bool Whole;
    [Default(true)]
    public bool Interactable;
    [OnlyWith("RectTransform")]
    public ObjectLink Fill;

    [OnlyWith("RectTransform")]
    public ObjectLink Handle;
    public GameEvent OnChange;

    /// <summary>Соседи для геймпада и стрелок, как Navigation в Unity; не заданы — ближайший в ту сторону.</summary>
    public ObjectLink NavUp, NavDown, NavLeft, NavRight;

    internal string FillId, HandleId;

    public readonly float Part => Max > Min ? Math.Clamp((Value - Min) / (Max - Min), 0, 1) : 0;

    internal static Slider Read(ComponentReader c) => new()
    {
        Value = c.Float("Value", .5f),
        Min = c.Float("Min", 0),
        Max = c.Float("Max", 1),
        Whole = c.Bool("Whole", false),
        Interactable = c.Bool("Interactable", true),
        FillId = c.Text("Fill", ""),
        HandleId = c.Text("Handle", ""),
        Fill = new ObjectLink(c.Text("Fill", "")),
        Handle = new ObjectLink(c.Text("Handle", "")),
        OnChange = GameEvent.Read(c.Json("OnChange")),
        NavUp = new(c.Text("NavUp", "")),
        NavDown = new(c.Text("NavDown", "")),
        NavLeft = new(c.Text("NavLeft", "")),
        NavRight = new(c.Text("NavRight", "")),
    };
}

/// <summary>Галочка. Mark — что видно, когда включена.</summary>
[AddComponentMenu("interface")]
public struct Toggle : IComponent
{
    [Default(true)]
    public bool IsOn;

    [Default(true)]
    public bool Interactable;
    [OnlyWith("RectTransform")]
    public ObjectLink Mark;
    public GameEvent OnChange;

    /// <summary>Соседи для геймпада и стрелок, как Navigation в Unity; не заданы — ближайший в ту сторону.</summary>
    public ObjectLink NavUp, NavDown, NavLeft, NavRight;

    internal string MarkId;

    internal static Toggle Read(ComponentReader c) => new()
    {
        IsOn = c.Bool("IsOn", true),
        Interactable = c.Bool("Interactable", true),
        MarkId = c.Text("Mark", ""),
        Mark = new ObjectLink(c.Text("Mark", "")),
        OnChange = GameEvent.Read(c.Json("OnChange")),
        NavUp = new(c.Text("NavUp", "")),
        NavDown = new(c.Text("NavDown", "")),
        NavLeft = new(c.Text("NavLeft", "")),
        NavRight = new(c.Text("NavRight", "")),
    };
}

/// <summary>Поле ввода. Буквы — компонент Text на том же объекте.</summary>
[AddComponentMenu("interface")]
public struct InputField : IComponent
{
    [TextArea]
    public string Value;

    public string Placeholder;
    [Min(0f)]
    [Max(10000f)]
    public int MaxLength;
    public bool Password;

    [Default(true)]
    public bool Interactable;
    public GameEvent OnChange;

    /// <summary>Соседи для геймпада и стрелок, как Navigation в Unity; не заданы — ближайший в ту сторону.</summary>
    public ObjectLink NavUp, NavDown, NavLeft, NavRight;

    internal static InputField Read(ComponentReader c) => new()
    {
        Value = c.Text("Value", ""),
        Placeholder = c.Text("Placeholder", ""),
        MaxLength = (int)c.Float("MaxLength", 0),
        Password = c.Bool("Password", false),
        Interactable = c.Bool("Interactable", true),
        OnChange = GameEvent.Read(c.Json("OnChange")),
        NavUp = new(c.Text("NavUp", "")),
        NavDown = new(c.Text("NavDown", "")),
        NavLeft = new(c.Text("NavLeft", "")),
        NavRight = new(c.Text("NavRight", "")),
    };
}

/// <summary>Список: щелчок слева и справа листает. Options — по одному в строке или через запятую.</summary>
[AddComponentMenu("interface")]
public struct Dropdown : IComponent
{
    public string Options;
    [Min(0f)]
    [Max(1000f)]
    public int Value;
    [Default(true)]
    public bool Interactable;
    public GameEvent OnChange;

    /// <summary>Соседи для геймпада и стрелок, как Navigation в Unity; не заданы — ближайший в ту сторону.</summary>
    public ObjectLink NavUp, NavDown, NavLeft, NavRight;

    public readonly string[] All => (Options ?? "").Split(['\n', ','], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    internal static Dropdown Read(ComponentReader c) => new()
    {
        Options = c.Text("Options", ""),
        Value = (int)c.Float("Value", 0),
        Interactable = c.Bool("Interactable", true),
        OnChange = GameEvent.Read(c.Json("OnChange")),
        NavUp = new(c.Text("NavUp", "")),
        NavDown = new(c.Text("NavDown", "")),
        NavLeft = new(c.Text("NavLeft", "")),
        NavRight = new(c.Text("NavRight", "")),
    };
}

/// <summary>
/// Прокрутка: дети ездят колесом и полоской, за краем не видны. VerticalBar и HorizontalBar — своя полоса прокрутки
/// (Scrollbar), как у ScrollRect в Unity; не заданы — движок рисует тонкую полоску сам.
/// </summary>
[AddComponentMenu("interface")]
public record struct ScrollRect : IComponent
{
    [OnlyWith("Scrollbar")]
    public ObjectLink VerticalBar;

    [OnlyWith("Scrollbar")]
    public ObjectLink HorizontalBar;

    internal static ScrollRect Read(ComponentReader c) => new()
    {
        VerticalBar = new ObjectLink(c.Text("VerticalBar", "")),
        HorizontalBar = new ObjectLink(c.Text("HorizontalBar", "")),
    };
}
