using PG.Pages;

namespace PG;

/// <summary>Страницы, которые сейчас на экране. Их показывает движок.</summary>
public interface IUiPages
{
    UiElement? Find(string selector);

    IEnumerable<UiElement> FindAll(string selector);

    /// <summary>Мышь над кнопкой или панелью.</summary>
    bool MouseOver { get; }

    /// <summary>Корень страницы (UiDocument) или холста (Canvas) этого объекта; null — у объекта их нет.</summary>
    UiElement? RootOf(string objectId);

    /// <summary>Выбрать элемент холста этого объекта, как Selectable.Select() в Unity: геймпад и стрелки продолжат с него.</summary>
    void Select(string objectId);
}

/// <summary>
/// Интерфейс игры из кода: <c>Ui.SetText("#score", "100")</c>, <c>Ui.Find("#play")!.Clicked += Start</c>.
/// Ищет по CSS: "#имя", ".класс", "button". Элементы с вкладки «Интерфейс» — по имени: "#Health".
/// </summary>
public static class Ui
{
    private static IUiPages? Pages => World.Current?.Pages;

    public static UiElement? Find(string selector) => Pages?.Find(selector);

    public static IEnumerable<UiElement> FindAll(string selector) => Pages?.FindAll(selector) ?? [];

    /// <summary>Мышь сейчас над интерфейсом.</summary>
    public static bool MouseOver => Pages?.MouseOver ?? false;

    /// <summary>Показать курсор: меню, инвентарь. Пока true, герой мышью не крутит.</summary>
    public static bool CursorFree { get; set; }

    /// <summary>
    /// В меню нажали «Назад» (B, ○, Esc), а на странице нет onback: закрыть меню паузы, вернуться в игру.
    /// <c>Ui.BackPressed += () => Ui.Show(".pause", false);</c>
    /// </summary>
    public static event Action? BackPressed;

    /// <summary>Движок: «Назад» никто на странице не принял.</summary>
    public static void PressBack() => BackPressed?.Invoke();

    public static void SetText(string selector, string text)
    {
        if (Find(selector) is { } e) e.Text = text;
    }

    /// <summary>Полоска: value от 0 до 1.</summary>
    public static void SetProgress(string selector, float value) => Find(selector)?.Set("value", value.ToString(System.Globalization.CultureInfo.InvariantCulture));

    public static void Show(string selector, bool on)
    {
        if (Find(selector) is not { } e) return;
        if (on && e.Own.GetValueOrDefault("display") == "none") e.RemoveStyle("display");
        else if (!on) e.SetStyle("display", "none");
    }
}
