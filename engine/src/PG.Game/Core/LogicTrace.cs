namespace PG;

/// <summary>
/// Какие узлы «Логики» сработали — чтобы редактор подсветил их во время игры, как отладка Blueprint.
/// Собранный граф держит массив галочек по узлу (Register) и ставит свою при каждом шаге (дешевле записи не бывает);
/// раз в 0,15 с World печатает строку «[Logic] граф|узел,узел» — только если Enabled (её включает редактор,
/// в собранной игре строк нет).
/// </summary>
public static class LogicTrace
{
    public const string Mark = "[Logic] ";
    private const float Every = .15f;
    private static readonly List<(string Graph, string[] Nodes, bool[] Hits)> graphs = [];
    private static float waited;

    /// <summary>Печатать ли, что сработало. Редактор включает при запуске игры.</summary>
    public static bool Enabled { get; set; }

    /// <summary>Галочки узлов графа: generated code пишет <c>hits[k] = true</c>.</summary>
    public static bool[] Register(string graph, string[] nodes)
    {
        var hits = new bool[nodes.Length];
        lock (graphs) graphs.Add((graph, nodes, hits));
        return hits;
    }

    /// <summary>Конец кадра (World.Step): собрать галочки и сказать редактору.</summary>
    internal static void Flush(float delta)
    {
        if (!Enabled || (waited += delta) < Every) return;
        waited = 0;
        lock (graphs)
        {
            foreach (var (graph, nodes, hits) in graphs)
            {
                var fired = new List<string>();
                for (int i = 0; i < hits.Length; i++)
                    if (hits[i]) (hits[i], fired) = (false, [.. fired, nodes[i]]);
                if (fired.Count > 0) Console.WriteLine(Mark + graph + "|" + string.Join(",", fired));
            }
        }
    }

    // --- точки остановки (её 11.12, «Логика» до production, пункт 4) ----------------------------------------------------
    public const string StopMark = "[LogicStop] ";
    private static readonly Dictionary<string, HashSet<string>> wanted = [];
    private static readonly List<(string Graph, string[] Nodes, bool[] Breaks)> breaks = [];
    private static int stopping;

    /// <summary>Игра просит паузу: дошли до точки остановки. Движок ставит паузу в начале следующего кадра.</summary>
    public static volatile bool StopAsked;

    /// <summary>Галочки «здесь остановиться» по узлу графа: generated code проверяет <c>PgBreak[k]</c>. Ставит редактор (SetBreaks).</summary>
    public static bool[] Breaks(string graph, string[] nodes)
    {
        var on = new bool[nodes.Length];
        lock (breaks)
        {
            if (wanted.TryGetValue(graph, out var set))
                for (int i = 0; i < nodes.Length; i++) on[i] = set.Contains(nodes[i]);
            breaks.Add((graph, nodes, on));
        }
        return on;
    }

    /// <summary>Редактор: в графе graph останавливаться на этих узлах (остальные — нет). Пересобирать не нужно.</summary>
    public static void SetBreaks(string graph, IEnumerable<string> nodes)
    {
        lock (breaks)
        {
            var set = wanted[graph] = [.. nodes];
            foreach (var (g, names, on) in breaks)
                if (g == graph)
                    for (int i = 0; i < names.Length; i++) on[i] = set.Contains(names[i]);
        }
    }

    /// <summary>
    /// Дошли до узла с точкой остановки: сказать редактору, где и какие значения пришли во входы, и попросить паузу.
    /// pairs — имя входа, значение, имя, значение… За кадр — одна остановка (у тысячи объектов — первая), до Resume.
    /// </summary>
    public static void Stop(string graph, string node, params object?[] pairs) => StopWith(graph, node, [], pairs);

    /// <summary>
    /// То же и значения проводов: wires — пары «номер провода, значение» (сборщик «Логики» — метод PgWires: провода,
    /// которые можно посчитать в любой миг, — переменные и математика над ними). Строка: граф|узел|входы|провода.
    /// </summary>
    public static void StopWith(string graph, string node, object?[] wires, params object?[] pairs)
    {
        if (Interlocked.Exchange(ref stopping, 1) == 1) return;
        Console.WriteLine(StopMark + graph + "|" + node + "|" + Pairs(pairs) + "|" + Pairs(wires));
        StopAsked = true;
    }

    private static string Pairs(object?[] pairs)
    {
        var values = new List<string>();
        for (int i = 0; i + 1 < pairs.Length; i += 2)
            values.Add($"{pairs[i]}={Show(pairs[i + 1])}".Replace(";", ",").Replace("|", "/"));
        return string.Join(";", values);
    }

    /// <summary>
    /// Игра пошла дальше (сняли паузу, шаг кадра): можно останавливаться снова. Просьба о паузе, которую движок ещё
    /// не исполнил, тоже снимается: иначе «дальше», нажатое раньше следующего кадра, тут же снова ставило бы паузу.
    /// </summary>
    public static void Resume()
    {
        StopAsked = false;
        stopping = 0;
    }

    private static string Show(object? value) => value switch
    {
        null => "—",
        ObjectLink link => link.Exists ? link.Name : "—",
        float f => f.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture),
        System.Numerics.Vector3 v => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"({v.X:0.##}, {v.Y:0.##}, {v.Z:0.##})"),
        IFormattable f => f.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
        _ => value.ToString() ?? "",
    };
}
