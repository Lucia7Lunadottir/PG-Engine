using System.Globalization;
using System.Text.Json;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.Profiling;

/// <summary>
/// Окно «Профайлер» на C#: сколько времени уходит на кадр, на что именно и сколько занято памяти.
/// Сверху — итог и «Заморозить», под ним график кадров (<see cref="FrameGraph"/>), список частей кадра
/// (<see cref="ProfileRows"/>: самое долгое сверху, модели — внутри «непрозрачного») и строка памяти.
/// <para>
/// Отчёты шлёт идущая игра, пока вкладку профайлера видно; редактор копит их, окно забирает командой profiler_reports.
/// </para>
/// </summary>
public sealed class ProfilerWindow : EditorWindow
{
    private readonly FrameGraph graph = new();
    private readonly ProfileRows rows = new();
    private readonly HashSet<string> opened = [];
    private readonly ScrollView table = new();
    private readonly Label head = new();
    private readonly Label memory = new();
    private readonly Button freeze = new();
    private int run = -1;
    private long counted;                                               // сколько отчётов пришло за этот запуск
    private readonly Dictionary<long, ProfileReport> past = [];          // история: отчёты кадров, что ещё на графике

    /// <summary>«Заморозить»: новые отчёты не показываются, можно спокойно рассмотреть числа.</summary>
    public bool Paused { get; private set; }

    public FrameGraph Graph => graph;

    public ProfileRows Rows => rows;

    /// <summary>Итог сверху и строка памяти — как показаны сейчас.</summary>
    public string Head => head.text;

    public string Memory => memory.text;

    public override void CreateGUI()
    {
        titleContent = "Profiler";
        EditorWords.Load(ProfileMath.Words);
        var root = rootVisualElement;
        root.AddToClassList("pf-window");
        var top = new Row();
        top.AddToClassList("pf-top");
        head.AddToClassList("pf-head");
        freeze.text = EditorWords.Of("profiler.freeze");
        freeze.clicked += () =>
        {
            Paused = !Paused;
            freeze.EnableInClassList("an-on", Paused);
            if (!Paused) graph.Release();
        };
        graph.Picked += Look;
        top.Add(head);
        top.Add(freeze);
        root.Add(top);
        root.Add(graph);
        root.Add(Header());
        table.AddToClassList("pf-table");
        root.Add(table);
        memory.AddToClassList("pf-memory");
        root.Add(memory);
        Reset();
        Load();
    }

    public override void OnHierarchyChange() => Load();

    private static Row Header()
    {
        var header = new Row();
        header.AddToClassList("pf-row");
        header.AddToClassList("pf-header");
        header.Add(Cell(EditorWords.Of("profiler.part"), "pf-name"));
        header.Add(Cell(EditorWords.Of("profiler.average"), "pf-number"));
        header.Add(Cell(EditorWords.Of("profiler.worst"), "pf-number"));
        return header;
    }

    private static Label Cell(string text, string kind)
    {
        var cell = new Label(text);
        cell.AddToClassList(kind);
        return cell;
    }

    /// <summary>Игру запустили заново (или ещё не запускали): чистый лист.</summary>
    private void Reset()
    {
        graph.Forget();
        past.Clear();
        counted = 0;
        rows.Clear();
        table.Clear();
        head.text = EditorWords.Of("profiler.start");
        memory.text = "";
    }

    /// <summary>Забрать у редактора отчёты, которые пришли от игры.</summary>
    private void Load()
    {
        JsonElement answer;
        try
        {
            answer = ExtensionHost.Current.Bridge.Call("profiler_reports");
        }
        catch (EditorException)
        {
            return;
        }
        int now = answer.GetProperty("run").GetInt32();
        if (now != run)
        {
            run = now;
            Reset();
        }
        foreach (var report in answer.GetProperty("reports").EnumerateArray()) Show(ProfileReport.Read(report));
    }

    /// <summary>Показать отчёт. На «Заморозить» — пропустить.</summary>
    public void Show(ProfileReport report)
    {
        if (report.Frames.Length == 0) return;
        long number = ++counted;
        past[number] = report;                                          // история пишется и на паузе: потом можно посмотреть
        while (past.Count > FrameGraph.History) past.Remove(past.Keys.Min());
        graph.Add(report.Frames, number);
        if (Paused) return;
        Display(report);
    }

    /// <summary>Щёлкнули по кадру на графике: его отчёт, и всё стоит, пока не нажмут «Заморозить» ещё раз.</summary>
    private void Look(long number)
    {
        if (!past.TryGetValue(number, out var report)) return;
        Paused = true;
        freeze.EnableInClassList("an-on", true);
        Display(report);
    }

    private void Display(ProfileReport report)
    {
        head.text = report.Head();
        rows.Show(report.Parts);
        memory.text = report.Memory();
        Fill();
    }

    private void Fill()
    {
        table.Clear();
        foreach (var row in rows.Top)
        {
            table.Add(Line(row, 0));
            if (!opened.Contains(row.Name)) continue;
            foreach (var inside in row.Inside) table.Add(Line(inside, 1));
        }
    }

    /// <summary>Строка списка: название и два времени. Долгие — красным (дольше кадра на 60) и жёлтым (дольше его трети).</summary>
    private Row Line(ProfileRow row, int level)
    {
        var line = new Row();
        line.AddToClassList("pf-row");
        line.style.paddingLeft = 6 + level * 18;
        string arrow = row.Inside.Count == 0 ? "" : opened.Contains(row.Name) ? "▾ " : "▸ ";
        line.Add(Cell(arrow + ProfileMath.Title(row.Name), "pf-name"));
        foreach (double ms in (double[])[row.Average, row.Worst])
        {
            var cell = Cell(ms.ToString("F2", CultureInfo.InvariantCulture), "pf-number");
            if (ms > ProfileMath.Good) cell.AddToClassList("pf-slow");
            else if (ms > ProfileMath.Good / 3) cell.AddToClassList("pf-warm");
            line.Add(cell);
        }
        if (row.Inside.Count > 0)
            line.RegisterCallback<ClickEvent>(_ =>
            {
                if (!opened.Remove(row.Name)) opened.Add(row.Name);
                Fill();
            });
        return line;
    }
}
