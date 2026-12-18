using PG.Core;

namespace PG.UI;

/// <summary>В какую сторону растёт значение полосы прокрутки, как Direction у Scrollbar в Unity.</summary>
public enum ScrollbarDirection
{
    LeftToRight,
    RightToLeft,
    BottomToTop,
    TopToBottom,
}

/// <summary>
/// Полоса прокрутки, как Scrollbar в Unity. Handle — ползунок внутри полосы: его размер — какая часть списка видна,
/// место — насколько прокручено. ScrollRect, у которого эта полоса указана, двигается вместе с ней.
/// </summary>
[AddComponentMenu("interface")]
public struct Scrollbar : IComponent
{
    /// <summary>Насколько прокручено: 0 — начало, 1 — конец.</summary>
    [Min(0f)]
    [Max(1f)]
    public float Value;

    /// <summary>Какая часть полосы занята ползунком: 1 — список целиком помещается.</summary>
    [Default(1f)]
    [Min(0f)]
    [Max(1f)]
    public float Size;

    public ScrollbarDirection Direction;

    [Default(true)]
    public bool Interactable;

    [OnlyWith("RectTransform")]
    public ObjectLink Handle;

    public GameEvent OnChange;

    internal static Scrollbar Read(ComponentReader c) => new()
    {
        Value = Math.Clamp(c.Float("Value", 0), 0, 1),
        Size = Math.Clamp(c.Float("Size", 1), 0, 1),
        Direction = c.Enum("Direction", ScrollbarDirection.BottomToTop),
        Interactable = c.Bool("Interactable", true),
        Handle = new ObjectLink(c.Text("Handle", "")),
        OnChange = GameEvent.Read(c.Json("OnChange")),
    };
}

/// <summary>
/// События наведения, нажатия и выбора, как EventTrigger в Unity. Выбор (Select) — когда элемент подсветили геймпадом,
/// стрелками или мышью; Submit — нажали (A, ✕, Enter); Cancel — «Назад» (B, ○, Esc).
/// </summary>
[AddComponentMenu("interface")]
public struct EventTrigger : IComponent
{
    public GameEvent OnPointerEnter;
    public GameEvent OnPointerExit;
    public GameEvent OnPointerDown;
    public GameEvent OnPointerUp;
    public GameEvent OnPointerClick;
    public GameEvent OnSelect;
    public GameEvent OnDeselect;
    public GameEvent OnSubmit;
    public GameEvent OnCancel;

    internal static EventTrigger Read(ComponentReader c) => new()
    {
        OnPointerEnter = GameEvent.Read(c.Json("OnPointerEnter")),
        OnPointerExit = GameEvent.Read(c.Json("OnPointerExit")),
        OnPointerDown = GameEvent.Read(c.Json("OnPointerDown")),
        OnPointerUp = GameEvent.Read(c.Json("OnPointerUp")),
        OnPointerClick = GameEvent.Read(c.Json("OnPointerClick")),
        OnSelect = GameEvent.Read(c.Json("OnSelect")),
        OnDeselect = GameEvent.Read(c.Json("OnDeselect")),
        OnSubmit = GameEvent.Read(c.Json("OnSubmit")),
        OnCancel = GameEvent.Read(c.Json("OnCancel")),
    };
}

/// <summary>
/// Курсор для меню, как CursorVisibleMenuChanger из её пакета Menu: пока объект включён, курсор свободен и виден;
/// выключили объект (закрыли меню) — курсор снова у героя.
/// </summary>
[AddComponentMenu("interface")]
public struct MenuCursor : IComponent
{
    internal bool Shown;

    internal static MenuCursor Read(ComponentReader _) => new();
}

/// <summary>Список (Dropdown) сам показывает «Полный экран / Окно» и переключает режим окна игры.</summary>
[AddComponentMenu("interface")]
public record struct ScreenModeList : IComponent
{
    internal static ScreenModeList Read(ComponentReader _) => default;
}

/// <summary>Список (Dropdown) сам показывает разрешения экрана и меняет размер окна игры.</summary>
[AddComponentMenu("interface")]
public record struct ResolutionList : IComponent
{
    internal static ResolutionList Read(ComponentReader _) => default;
}

/// <summary>
/// Надпись (Text на том же объекте) показывает «{company}» и «{ver}» как компанию и версию со страницы Game настроек
/// проекта, как VersionSelector из её пакета Menu: «© {company} | {ver}».
/// </summary>
[AddComponentMenu("interface")]
public record struct VersionText : IComponent
{
    public const string CompanyKey = "{company}", VersionKey = "{ver}";

    /// <summary>Надпись с подставленными компанией и версией.</summary>
    public static string Fill(string text) => text.Replace(CompanyKey, Application.Company).Replace(VersionKey, Application.Version);

    internal static VersionText Read(ComponentReader _) => default;
}

/// <summary>Включает курсор, пока на сцене есть включённый MenuCursor.</summary>
public sealed class MenuCursorSystem : ISystem
{
    private Friflo.Engine.ECS.ArchetypeQuery<MenuCursor> menus = null!;
    private bool freedByMenu;

    public string Name => nameof(MenuCursorSystem);

    public int Order => 900;

    public void Start(World world)
    {
        menus = world.Store.Query<MenuCursor>();
        freedByMenu = false;
    }

    public void Run()
    {
        bool anyOpen = false;
        foreach (var entity in menus.Entities)
        {
            if (entity.Enabled) anyOpen = true;
        }
        if (anyOpen && !Ui.CursorFree)
        {
            Ui.CursorFree = true;
            freedByMenu = true;
        }
        else if (!anyOpen && freedByMenu)
        {
            Ui.CursorFree = false;
            freedByMenu = false;
        }
    }
}
