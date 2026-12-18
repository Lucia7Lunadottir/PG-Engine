using System.Numerics;
using PG.Core;

namespace PG.UI;

public enum GroupKind { Row, Column, Grid }

public enum ChildCorner { UpperLeft, UpperCenter, UpperRight, MiddleLeft, MiddleCenter, MiddleRight, LowerLeft, LowerCenter, LowerRight }

/// <summary>Сам расставляет детей: HorizontalLayoutGroup, VerticalLayoutGroup и GridLayoutGroup.</summary>
public record struct LayoutGroup : IComponent
{
    public GroupKind Kind;
    public float Left, Right, Top, Bottom;
    public Vector2 Spacing;
    public ChildCorner Align;

    /// <summary>Размер детей решает группа: по содержимому.</summary>
    public bool ControlWidth, ControlHeight;

    /// <summary>Отдать детям всё свободное место.</summary>
    public bool ExpandWidth, ExpandHeight;

    public bool Reverse;

    /// <summary>Сетка: размер клетки и сколько в ряду; 0 — сколько влезет.</summary>
    public Vector2 Cell;
    public int Columns;

    internal static LayoutGroup Read(ComponentReader c, GroupKind kind)
    {
        float gap = c.Float("Spacing", 0);
        return new LayoutGroup
        {
            Kind = kind,
            Left = c.Float("Left", 0),
            Right = c.Float("Right", 0),
            Top = c.Float("Top", 0),
            Bottom = c.Float("Bottom", 0),
            Spacing = kind == GroupKind.Grid ? c.Vector2("Spacing", default) : new(gap),
            Align = c.Enum("Align", ChildCorner.UpperLeft),
            ControlWidth = c.Bool("ControlWidth", false),
            ControlHeight = c.Bool("ControlHeight", false),
            ExpandWidth = c.Bool("ExpandWidth", false),
            ExpandHeight = c.Bool("ExpandHeight", false),
            Reverse = c.Bool("Reverse", false),
            Cell = c.Vector2("Cell", new(100)),
            Columns = (int)c.Float("Columns", 0),
        };
    }
}

/// <summary>Размер объекта — по содержимому: надписи, картинке или детям.</summary>
[AddComponentMenu("interface")]
public record struct ContentSizeFitter : IComponent
{
    public bool Width;

    [Default(true)]
    public bool Height;

    internal static ContentSizeFitter Read(ComponentReader c) => new() { Width = c.Bool("Width", false), Height = c.Bool("Height", true) };
}

/// <summary>Что группе-родителю знать об этом ребёнке. Меньше нуля — решай сама.</summary>
[AddComponentMenu("interface")]
public record struct LayoutElement : IComponent
{
    [Default(-1f)]
    [Min(-1f)]
    [Max(100000f)]
    public float PreferredWidth;

    [Default(-1f)]
    [Min(-1f)]
    [Max(100000f)]
    public float PreferredHeight;

    [Default(-1f)]
    [Min(-1f)]
    [Max(100000f)]
    public float FlexibleWidth;

    [Default(-1f)]
    [Min(-1f)]
    [Max(100000f)]
    public float FlexibleHeight;

    /// <summary>Группа его не трогает.</summary>
    public bool Ignore;

    internal static LayoutElement Read(ComponentReader c) => new()
    {
        PreferredWidth = c.Float("PreferredWidth", -1),
        PreferredHeight = c.Float("PreferredHeight", -1),
        FlexibleWidth = c.Float("FlexibleWidth", -1),
        FlexibleHeight = c.Float("FlexibleHeight", -1),
        Ignore = c.Bool("Ignore", false),
    };
}

/// <summary>Компоненты интерфейса.</summary>
public static class CanvasComponents
{
    public const string Horizontal = "HorizontalLayoutGroup", Vertical = "VerticalLayoutGroup", Grid = "GridLayoutGroup", Button = "Button";

    public static void AddTo(GameCode code)
    {
        code.AddComponent(nameof(RectTransform), RectTransform.Read);
        code.AddComponent(nameof(Canvas), Canvas.Read);
        code.AddComponent(nameof(CanvasGroup), CanvasGroup.Read);
        code.AddComponent(nameof(Image), Image.Read);
        code.AddComponent(nameof(Text), Text.Read);
        code.AddComponent(nameof(Shadow), Shadow.Read);
        code.AddComponent(nameof(Outline), Outline.Read);
        code.AddComponent(nameof(Mask), Mask.Read);
        code.AddComponent(Button, UiButton.Read);
        code.AddComponent(nameof(TabBar), TabBar.Read);
        code.AddComponent(nameof(Slider), Slider.Read);
        code.AddComponent(nameof(Toggle), Toggle.Read);
        code.AddComponent(nameof(InputField), InputField.Read);
        code.AddComponent(nameof(Dropdown), Dropdown.Read);
        code.AddComponent(nameof(ScrollRect), ScrollRect.Read);
        code.AddComponent(nameof(Scrollbar), Scrollbar.Read);
        code.AddComponent(nameof(EventTrigger), EventTrigger.Read);
        code.AddComponent(nameof(MenuCursor), MenuCursor.Read);
        code.AddComponent(nameof(ScreenModeList), ScreenModeList.Read);
        code.AddComponent(nameof(ResolutionList), ResolutionList.Read);
        code.AddComponent(nameof(VersionText), VersionText.Read);
        code.AddComponent(nameof(ButtonLooks), ButtonLooks.Read);
        PG.Settings.PlayerOptions.AddTo(code);
        code.AddSystem<MenuCursorSystem>();
        PauseMenu.AddTo(code);
        code.AddCall("GameObject", "SetActive", "bool", static (entity, argument) => new ObjectLink(entity).SetActive(argument.Bool));     // как SetActive в Unity: кнопка открывает и закрывает панель
        code.AddCall("Object", "Select", "", static (entity, _) => World.Current?.Pages?.Select(World.Current.IdOf(entity)));
        code.AddCall("Object", "RestartScene", "", static (_, _) => Scenes.Restart());
        code.AddCall("Object", "DeleteSaves", "", static (_, _) => SaveGame.DeleteAll());
        code.AddComponent(Horizontal, c => LayoutGroup.Read(c, GroupKind.Row));
        code.AddComponent(Vertical, c => LayoutGroup.Read(c, GroupKind.Column));
        code.AddComponent(Grid, c => LayoutGroup.Read(c, GroupKind.Grid));
        code.AddComponent(nameof(ContentSizeFitter), ContentSizeFitter.Read);
        code.AddComponent(nameof(LayoutElement), LayoutElement.Read);
    }
}
