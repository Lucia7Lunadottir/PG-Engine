using System.Numerics;
using System.Text.Json;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.Graphs;

/// <summary>
/// Поиск узлов: окошко у мыши со строкой поиска и списком узлов по категориям. Набираешь «шум» или noise — остаётся Noise;
/// Enter ставит лучший из найденных (сначала тот, что так и называется: «add» — это Add, а не Additive), щелчок — выбранный.
/// Escape или щелчок мимо — закрыть.
/// </summary>
public sealed class NodeSearch : VisualElement
{
    private const float Wide = 360;
    private const float High = 420;

    /// <summary>
    /// Узел в списке: имя, подпись и слова, по которым он ещё находится (категория, подписи на других языках).
    /// Shown — как имя написано в строке: у своих видов графов имя «Вид.Узел», а видно только «Узел».
    /// </summary>
    private sealed record Entry(string Category, string Name, string Caption, string Words, string Shown);

    private readonly TextField search = new();
    private readonly VisualElement panel = new();
    private readonly ScrollView list = new();
    private List<Entry> entries = [];
    private Action<string>? chosen;
    private bool refocus;

    public NodeSearch()
    {
        AddToClassList("pg-menu-back");
        panel.AddToClassList("gr-search");
        list.AddToClassList("gr-search-list");
        search.RegisterValueChangedCallback(_ => Fill());
        search.RegisterCallback<FocusOutEvent>(Left);
        RegisterCallback<PointerDownEvent>(e => { if (!panel.layout.Contains(e.position)) Close(); });        // щёлкнули мимо окошка
        panel.Add(search);
        panel.Add(list);
        Add(panel);
        style.display = DisplayStyle.None;
    }

    public bool IsOpen => style.display.value != DisplayStyle.None;

    /// <summary>Имена узлов, которые сейчас видно, по порядку списка.</summary>
    public IReadOnlyList<string> Shown => [.. Fitting().Select(e => e.Name)];

    /// <summary>Что напечатано в строке поиска.</summary>
    public string Text
    {
        get => search.value;
        set
        {
            search.SetValueWithoutNotify(value);
            Fill();
        }
    }

    /// <summary>Открыть у точки at (в окне размером size). groups — ответ graph_node_list; pick — что делать с выбранным узлом.</summary>
    public void Open(Vector2 at, Vector2 size, JsonElement groups, Action<string> pick)
    {
        entries = [.. groups.EnumerateArray().SelectMany(g => g[1].EnumerateArray().Select(n =>
            new Entry(g[0].GetString() ?? "", n[0].GetString() ?? "", n[1].GetString() ?? "", n[2].GetString() ?? "",
                      n.GetArrayLength() > 3 ? n[3].GetString() ?? "" : n[0].GetString() ?? "")))];
        chosen = pick;
        search.placeholder = EditorWords.Of("hierarchy.search");
        search.SetValueWithoutNotify("");
        float left = Math.Clamp(at.X, 0, Math.Max(0, size.X - Wide));
        float top = Math.Clamp(at.Y, 0, Math.Max(0, size.Y - High));
        panel.style.left = left;
        panel.style.top = top;
        style.display = DisplayStyle.Flex;
        Fill();
        search.Focus();
        refocus = true;
    }

    /// <summary>
    /// Такт окна. Поиск часто открывают отпусканием мыши (провод бросили в пустоте), а отпускание забирает ввод у строки
    /// поиска: возвращаем его на следующем такте — печатать можно сразу, без щелчка по строке.
    /// </summary>
    public void Tick()
    {
        if (!refocus || !IsOpen) return;
        refocus = false;
        search.Focus();
    }

    public void Close()
    {
        style.display = DisplayStyle.None;
        chosen = null;
    }

    /// <summary>Выбрать узел по имени, как щелчком по нему.</summary>
    public void Pick(string name)
    {
        var pick = chosen;
        Close();
        pick?.Invoke(name);
    }

    private void Left(FocusOutEvent e)
    {
        if (e.cancelled) Close();
        else if (e.submitted && Best() is { } best) Pick(best.Name);
    }

    private IEnumerable<Entry> Fitting()
    {
        string wanted = search.value.Trim();
        if (wanted.Length == 0) return entries;
        return entries.Where(e => $"{e.Shown} {e.Caption} {e.Words}".Contains(wanted, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Что поставит Enter: узел, чьё имя начинается с напечатанного, иначе первый найденный.</summary>
    private Entry? Best()
    {
        string wanted = search.value.Trim();
        var fitting = Fitting().ToList();
        return fitting.FirstOrDefault(e => wanted.Length > 0 && e.Shown.StartsWith(wanted, StringComparison.OrdinalIgnoreCase)) ?? fitting.FirstOrDefault();
    }

    private void Fill()
    {
        list.Clear();
        var best = search.value.Trim().Length > 0 ? Best() : null;
        foreach (var group in Fitting().GroupBy(e => e.Category))
        {
            var title = new Label(group.Key);
            title.AddToClassList("pg-group");
            list.Add(title);
            foreach (var entry in group)
            {
                string caption = entry.Caption.Length > 0 ? $"{entry.Shown}   {entry.Caption}" : entry.Shown;
                var pick = new Button(() => Pick(entry.Name)) { text = caption };
                pick.AddToClassList("pg-pick");
                if (entry == best) pick.AddToClassList("gr-best");
                list.Add(pick);
            }
        }
    }
}
