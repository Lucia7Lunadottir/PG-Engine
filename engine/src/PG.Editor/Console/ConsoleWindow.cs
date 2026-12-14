using System.Text.Json;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.ConsolePanel;

/// <summary>Сообщение в «Консоли»: номер, время, вид (info, warning, error), первая строка и сколько раз подряд повторилось.</summary>
public sealed record ConsoleLine(int Number, string Time, string Kind, string Line, int Count);

/// <summary>
/// Окно «Консоль» на C#: сообщения редактора и игры со значком и временем, кнопки-счётчики (они же фильтры по видам),
/// поиск, «Очистить», «Сложить» повторы, внизу — полный текст выбранного сообщения. Двойной щелчок по сообщению
/// с местом в коде («Файл.cs:12») открывает этот файл.
/// <para>
/// Сами сообщения хранит редактор (журнал): окно спрашивает их командой console_lines с выбранными видами и поиском
/// и получает последние подходящие. Сообщений может быть тысячи, а показать и прочитать можно сотни.
/// </para>
/// </summary>
public sealed class ConsoleWindow : EditorWindow
{
    /// <summary>Виды сообщений — в том порядке, в каком стоят кнопки-счётчики.</summary>
    public static readonly string[] Kinds = ["info", "warning", "error"];

    private const int DoubleClickMs = 400;

    private readonly HashSet<string> shownKinds = [.. Kinds];
    private readonly Dictionary<string, Button> filters = [];
    private readonly ScrollView list = new();
    private readonly Label details = new();
    private readonly TextField search = new();
    private readonly Button collapse = new();
    private List<ConsoleLine> lines = [];
    private string shape = "";
    private int chosen = -1;
    private int lastSeen = -1;
    private long lastClick;
    private bool collapsing;

    /// <summary>Сообщения, которые сейчас показаны.</summary>
    public IReadOnlyList<ConsoleLine> Lines => lines;

    /// <summary>Номер выбранного сообщения (−1 — ничего).</summary>
    public int Chosen => chosen;

    private static JsonElement Call(string name, Dictionary<string, object?>? with = null) => ExtensionHost.Current.Bridge.Call(name, with);

    public override void CreateGUI()
    {
        titleContent = "Console";
        EditorWords.Load(["console.clear", "console.collapse", "hierarchy.search", "console.more"]);
        var root = rootVisualElement;
        root.AddToClassList("cs-window");
        root.Add(Bar());
        list.AddToClassList("cs-list");
        root.Add(list);
        var bottom = new ScrollView();
        bottom.AddToClassList("cs-details");
        details.AddToClassList("cs-details-text");
        bottom.Add(details);
        root.Add(bottom);
        Load();
    }

    public override void OnHierarchyChange() => Load();

    public override void OnSelectionChange() => Load();

    /// <summary>Полоска сверху: «Очистить», «Сложить», поиск и три кнопки-счётчика.</summary>
    private Row Bar()
    {
        var bar = new Row();
        bar.AddToClassList("cs-bar");
        bar.Add(new Button(() => { Call("console_clear"); Load(); }) { text = EditorWords.Of("console.clear") });
        collapse.text = EditorWords.Of("console.collapse");
        collapse.clicked += () =>
        {
            collapsing = !collapsing;
            Call("console_collapse", new() { ["on"] = collapsing });
            collapse.EnableInClassList("cs-on", collapsing);
        };
        bar.Add(collapse);
        search.placeholder = EditorWords.Of("hierarchy.search");
        search.AddToClassList("cs-search");
        search.RegisterValueChangedCallback(_ => Load());
        bar.Add(search);
        foreach (var kind in Kinds)
        {
            var filter = new Button(() => Toggle(kind)) { text = "0" };
            filter.AddToClassList("cs-filter");
            filter.AddToClassList("cs-on");
            filters[kind] = filter;
            bar.Add(filter);
        }
        return bar;
    }

    /// <summary>Кнопка-счётчик: показывать ли сообщения этого вида.</summary>
    private void Toggle(string kind)
    {
        if (!shownKinds.Remove(kind)) shownKinds.Add(kind);
        filters[kind].EnableInClassList("cs-on", shownKinds.Contains(kind));
        Load();
    }

    /// <summary>Спросить редактор, что показывать. Список перестраивается, только если ответ другой.</summary>
    private void Load()
    {
        JsonElement answer;
        try
        {
            answer = Call("console_lines", new() { ["kinds"] = shownKinds.ToArray(), ["search"] = search.value });
        }
        catch (EditorException)
        {
            return;
        }
        string now = answer.GetRawText();
        if (now == shape) return;
        shape = now;
        lines = [.. answer.GetProperty("lines").EnumerateArray().Select(e => new ConsoleLine(
            e.GetProperty("n").GetInt32(), e.GetProperty("time").GetString() ?? "", e.GetProperty("kind").GetString() ?? "info",
            e.GetProperty("line").GetString() ?? "", e.GetProperty("count").GetInt32()))];
        var icons = answer.GetProperty("icons");
        foreach (var kind in Kinds)
        {
            var filter = filters[kind];
            filter.Clear();
            filter.text = "";
            filter.Add(new Image { source = icons.GetProperty(kind).GetString() ?? "" });
            filter.Add(new Label(answer.GetProperty("counts").GetProperty(kind).GetInt32().ToString()));
        }
        collapsing = answer.GetProperty("collapse").GetBoolean();
        collapse.EnableInClassList("cs-on", collapsing);
        Rebuild(icons, answer.GetProperty("hidden").GetInt32());
    }

    private void Rebuild(JsonElement icons, int hidden)
    {
        list.Clear();
        if (hidden > 0)                                 // старые сообщения есть, но не показаны: найти их можно поиском
        {
            var more = new Label(EditorWords.Of("console.more", hidden));
            more.AddToClassList("cs-more");
            list.Add(more);
        }
        VisualElement? last = null;
        for (int i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var row = new Row();
            row.AddToClassList("cs-row");
            row.EnableInClassList("cs-even", i % 2 == 0);
            row.EnableInClassList("cs-chosen", line.Number == chosen);
            var icon = new Image { source = icons.GetProperty(line.Kind).GetString() ?? "" };
            icon.AddToClassList("cs-icon");
            row.Add(icon);
            string repeats = line.Count > 1 ? $"    ×{line.Count}" : "";
            var text = new Label($"{line.Time}   {line.Line}{repeats}");
            text.AddToClassList("cs-text");
            row.Add(text);
            row.RegisterCallback<ClickEvent>(_ => Click(line.Number));
            list.Add(row);
            last = row;
        }
        bool news = lines.Count > 0 && lines[^1].Number != lastSeen;
        if (lines.Count > 0) lastSeen = lines[^1].Number;
        if (news) last?.ScrollIntoView();               // новое сообщение всегда видно
        if (chosen >= 0 && lines.All(l => l.Number != chosen)) Choose(-1);
    }

    /// <summary>Щелчок — выбрать и показать полный текст; второй щелчок сразу следом — открыть место в коде.</summary>
    private void Click(int number)
    {
        long now = Environment.TickCount64;
        bool twice = number == chosen && now - lastClick <= DoubleClickMs;
        lastClick = twice ? 0 : now;
        Choose(number);
        if (twice) Call("console_open", new() { ["n"] = number });
    }

    private void Choose(int number)
    {
        chosen = number;
        details.text = number < 0 ? "" : Call("console_text", new() { ["n"] = number }).GetString() ?? "";
        shape = "";                                     // выбранная строка подсвечена: перестроить
        Load();
    }
}
