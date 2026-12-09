using System.Numerics;
using PG.Core;

namespace PG.UI;

/// <summary>Кнопка. Цвета умножаются на цвет картинки. В «Свойствах» называется Button.</summary>
public struct UiButton : IComponent
{
    public bool Interactable;
    public Vector3 HoverColor, PressedColor, DisabledColor;

    /// <summary>Во сколько раз больше под мышью.</summary>
    public float HoverScale;

    /// <summary>Сколько секунд меняется цвет.</summary>
    public float FadeTime;

    public GameEvent OnClick;

    internal static UiButton Read(ComponentReader c) => new()
    {
        Interactable = c.Bool("Interactable", true), HoverColor = c.Color("HoverColor", new(.85f)), PressedColor = c.Color("PressedColor", new(.65f)), DisabledColor = c.Color("DisabledColor", new(.5f)),
        HoverScale = c.Float("HoverScale", 1), FadeTime = c.Float("FadeTime", .1f), OnClick = GameEvent.Read(c.Json("OnClick")),
    };
}

/// <summary>Ползунок. Fill — что растягивается, Handle — что ездит.</summary>
public struct Slider : IComponent
{
    public float Value, Min, Max;

    /// <summary>Только целые.</summary>
    public bool Whole;
    public bool Interactable;
    public ObjectLink Fill, Handle;
    public GameEvent OnChange;

    internal string FillId, HandleId;

    public readonly float Part => Max > Min ? Math.Clamp((Value - Min) / (Max - Min), 0, 1) : 0;

    internal static Slider Read(ComponentReader c) => new()
    {
        Value = c.Float("Value", .5f), Min = c.Float("Min", 0), Max = c.Float("Max", 1), Whole = c.Bool("Whole", false), Interactable = c.Bool("Interactable", true),
        FillId = c.Text("Fill", ""), HandleId = c.Text("Handle", ""), Fill = new ObjectLink(c.Text("Fill", "")), Handle = new ObjectLink(c.Text("Handle", "")), OnChange = GameEvent.Read(c.Json("OnChange")),
    };
}

/// <summary>Галочка. Mark — что видно, когда включена.</summary>
public struct Toggle : IComponent
{
    public bool IsOn, Interactable;
    public ObjectLink Mark;
    public GameEvent OnChange;

    internal string MarkId;

    internal static Toggle Read(ComponentReader c) => new()
    {
        IsOn = c.Bool("IsOn", true), Interactable = c.Bool("Interactable", true), MarkId = c.Text("Mark", ""), Mark = new ObjectLink(c.Text("Mark", "")), OnChange = GameEvent.Read(c.Json("OnChange")),
    };
}

/// <summary>Поле ввода. Буквы — компонент Text на том же объекте.</summary>
public struct InputField : IComponent
{
    public string Value, Placeholder;
    public int MaxLength;
    public bool Password, Interactable;
    public GameEvent OnChange;

    internal static InputField Read(ComponentReader c) => new()
    {
        Value = c.Text("Value", ""), Placeholder = c.Text("Placeholder", ""), MaxLength = (int)c.Float("MaxLength", 0), Password = c.Bool("Password", false), Interactable = c.Bool("Interactable", true), OnChange = GameEvent.Read(c.Json("OnChange")),
    };
}

/// <summary>Список: щелчок слева и справа листает. Options — по одному в строке или через запятую.</summary>
public struct Dropdown : IComponent
{
    public string Options;
    public int Value;
    public bool Interactable;
    public GameEvent OnChange;

    public readonly string[] All => (Options ?? "").Split(['\n', ','], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    internal static Dropdown Read(ComponentReader c) => new()
    {
        Options = c.Text("Options", ""), Value = (int)c.Float("Value", 0), Interactable = c.Bool("Interactable", true), OnChange = GameEvent.Read(c.Json("OnChange")),
    };
}

/// <summary>Прокрутка: дети ездят колесом и полоской, за краем не видны.</summary>
public record struct ScrollRect : IComponent
{
    internal static ScrollRect Read(ComponentReader c) => default;
}
