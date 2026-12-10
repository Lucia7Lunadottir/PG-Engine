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
}
