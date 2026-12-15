using System.Numerics;
using System.Text.Json;
using PG.Editor.InputActions;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.UiCanvas;

/// <summary>
/// Полоса над окнами вкладки «Интерфейс» — и над холстом, и над страницей HTML: что открыто (холсты сцены и страницы проекта),
/// «＋» с меню «Холст / Страница HTML» и экран для проверки (Full HD, Steam Deck…).
/// <para>
/// Сама ничего не хранит: что показать, спрашивает командой interface_state, а выбор просит командами interface_open,
/// interface_new, interface_screen (editor/pg_editor/app/remote_interface.py).
/// </para>
/// </summary>
public sealed class InterfaceBar : VisualElement
{
    private readonly Action<PopupMenu, Vector2> showMenu;
    private readonly DropdownField what = InputLook.Dropdown([]);
    private readonly DropdownField screens = InputLook.Dropdown([]);
    private List<(string Kind, string Title)> news = [];
    private string shape = "";

    /// <param name="showMenu">Показать меню у точки окна (у окна своё место для меню).</param>
    public InterfaceBar(Action<PopupMenu, Vector2> showMenu)
    {
        this.showMenu = showMenu;
        AddToClassList("if-bar");
        style.flexDirection = FlexDirection.Row;
        style.alignItems = Align.Center;
        what.AddToClassList("if-what");
        screens.AddToClassList("if-screen");
        what.RegisterValueChangedCallback(e => Do("interface_open", new() { ["key"] = e.newValue }));
        screens.RegisterValueChangedCallback(e => Do("interface_screen", new() { ["number"] = int.Parse(e.newValue, System.Globalization.CultureInfo.InvariantCulture) }));
        NewButton = InputLook.Small("＋", () => { }, EditorWords.Of("menu.create"));
        NewButton.RegisterCallback<ClickEvent>(_ => showMenu(NewMenu(), new Vector2(NewButton.layout.x, NewButton.layout.yMax)));
        var gap = new VisualElement();
        gap.AddToClassList("cv-gap");
        Add(what);
        Add(NewButton);
        Add(gap);
        Add(screens);
    }

    /// <summary>Что открыто: холсты и страницы.</summary>
    public DropdownField What => what;

    public DropdownField Screens => screens;

    /// <summary>«＋»: открывает меню, сам ничего не создаёт.</summary>
    public Button NewButton { get; }

    /// <summary>Меню «＋»: что можно создать.</summary>
    public PopupMenu NewMenu()
    {
        var menu = new PopupMenu();
        foreach (var (kind, title) in news) menu.Add(title, () => Do("interface_new", new() { ["kind"] = kind }));
        return menu;
    }

    /// <summary>Перечитать. Тот же ответ — ничего не трогаем.</summary>
    public void Load()
    {
        JsonElement answer;
        try
        {
            answer = ExtensionHost.Current.Bridge.Call("interface_state", []);
        }
        catch (EditorException)
        {
            return;
        }
        string now = answer.GetRawText();
        if (now == shape) return;
        shape = now;
        Show(answer);
    }

    /// <summary>Показать ответ редактора (без разговора с ним: так полосу проверяют тесты).</summary>
    public void Show(JsonElement answer)
    {
        InputLook.Retitle(what, Pairs(answer.GetProperty("items")));
        what.SetValueWithoutNotify(answer.GetProperty("chosen").GetString() ?? "");
        what.tooltip = answer.GetProperty("hint").GetString() ?? "";
        InputLook.Retitle(screens, Pairs(answer.GetProperty("screens")));
        screens.SetValueWithoutNotify(answer.GetProperty("screen").GetString() ?? "0");
        news = [.. Pairs(answer.GetProperty("new")).Select(c => (c.Value, c.Title))];
    }

    private static List<Choice> Pairs(JsonElement list) =>
        [.. list.EnumerateArray().Select(p => new Choice(p[0].GetString() ?? "", p[1].GetString() ?? ""))];

    private void Do(string name, Dictionary<string, object?> with)
    {
        try
        {
            ExtensionHost.Current.Bridge.Call(name, with);
        }
        catch (EditorException)
        {
        }
        Load();
    }
}
