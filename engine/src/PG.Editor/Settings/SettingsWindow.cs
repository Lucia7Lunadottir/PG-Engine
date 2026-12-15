using System.Text.Json;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.Settings;

/// <summary>
/// Окно «Настройки» на C#: всё, что настраивается, в одном месте и с поиском. Слева — страницы по группам, справа —
/// открытая страница (<see cref="SettingsPage"/>).
/// <para>
/// Показано настоящими виджетами редактора, как «Свойства»: поля те же (цвет, файл, список с поиском). Страницы и значения
/// присылает редактор (команда settings_state); поиск окно делает само — по словам, которые редактор дал каждой странице.
/// </para>
/// </summary>
public sealed class SettingsWindow : EditorWindow
{
    private readonly TextField search = new();
    private readonly VisualElement list = new();
    private readonly SettingsPage page = new();
    private SettingsState state = SettingsState.Empty;
    private string shape = "";
    private string listed = "";

    public SettingsState State => state;

    public TextField Search => search;

    public SettingsPage Page => page;

    /// <summary>Страницы, которые сейчас видны в списке (после поиска).</summary>
    public IReadOnlyList<string> Listed => [.. state.Found(search.value).Select(p => p.Name)];

    private static JsonElement Call(string name, Dictionary<string, object?>? with = null) => ExtensionHost.Current.Bridge.Call(name, with);

    public override void CreateGUI()
    {
        titleContent = "Settings";
        EditorWords.Load(["settings.search", "settings.open", "settings.absent", "settings.add"]);
        var root = rootVisualElement;
        root.AddToClassList("st-window");
        root.style.flexDirection = FlexDirection.Column;
        search.placeholder = EditorWords.Of("settings.search");
        search.AddToClassList("pg-live");               // редактору: слать каждую букву, а не ждать Enter
        search.RegisterValueChangedCallback(_ => Searched());
        list.AddToClassList("st-list");
        list.style.flexDirection = FlexDirection.Column;
        page.Do += Do;
        var body = new Row();
        body.AddToClassList("st-body");
        body.style.alignItems = Align.FlexStart;
        body.Add(list);
        body.Add(page);
        root.Add(search);
        root.Add(body);
        Bindings.Watch(root, Load);                     // первым: поля страницы читают уже свежие значения
        Load();
    }

    public override void OnHierarchyChange() => Load();

    private void Load()
    {
        JsonElement answer;
        try
        {
            answer = Call("settings_state");
        }
        catch (EditorException)
        {
            return;
        }
        string raw = answer.GetRawText();
        if (raw == shape) return;
        shape = raw;
        state = SettingsState.Read(answer);
        Show();
    }

    private void Show()
    {
        ShowList();
        page.Show(state.Shown, search.value);
    }

    /// <summary>Список страниц: заголовки групп и под ними страницы, которые находит поиск. Строится заново, только когда он другой.</summary>
    private void ShowList()
    {
        var found = state.Found(search.value).Select(p => p.Name).ToHashSet();
        string now = $"{state.Page}|{string.Join(",", found.Order())}";
        if (now == listed) return;
        listed = now;
        list.Clear();
        foreach (var group in state.Groups)
        {
            var pages = group.Pages.Where(p => found.Contains(p.Name)).ToList();
            if (pages.Count == 0) continue;             // в группе ничего не нашлось — и заголовка нет
            var title = new Label(group.Title);
            title.AddToClassList("st-group");
            list.Add(title);
            foreach (var item in pages)
            {
                var row = new Button(() => Choose(item.Name)) { text = item.Title };
                row.AddToClassList("st-page");
                row.EnableInClassList("st-on", item.Name == state.Page);
                list.Add(row);
            }
        }
    }

    /// <summary>В поиске напечатали: открытая страница пропала из найденных — открыть первую найденную.</summary>
    private void Searched()
    {
        var found = state.Found(search.value);
        if (found.Count > 0 && found.All(p => p.Name != state.Page))
        {
            Choose(found[0].Name);
            return;
        }
        Show();
    }

    private void Choose(string name) => Do("settings_choose", new() { ["name"] = name });

    private void Do(string name, Dictionary<string, object?> with)
    {
        try
        {
            Call(name, with);
        }
        catch (EditorException)
        {
        }
        Load();
        Show();                                         // поиск мог поменяться, а ответ редактора — нет
    }
}
