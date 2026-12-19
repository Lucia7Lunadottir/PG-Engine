using System.Text.Json;

namespace PG.Core;

/// <summary>
/// Файл графа как он лежит на диске: узлы и провода по порядку. Одно чтение для всех графов (её 19.12: «единое API»):
/// Shader Graph и VFX Graph (GraphCode) и виды графов на общем API (NodeGraph: «Диалог», «Поведение», свои).
/// <para>
/// В файле <c>"nodes"</c> — {id: запись}; запись узла — <c>{"type", "x", "y", "values"}</c>, провода —
/// <c>{"type": "link", "from": [узел, выход], "to": [узел, вход]}</c>. Формат — docs/GRAPHS.md, «Файл».
/// </para>
/// </summary>
public sealed class GraphFile
{
    /// <summary>Сколько перегибов подряд можно пройти по проводу: дальше — круг, провод не считается.</summary>
    private const int MostBends = 64;

    private readonly List<GraphFileNode> nodes = [];
    private readonly List<GraphFileWire> wires = [];

    /// <summary>Узлы по порядку в файле.</summary>
    public IReadOnlyList<GraphFileNode> Nodes => nodes;

    /// <summary>Провода по порядку в файле.</summary>
    public IReadOnlyList<GraphFileWire> Wires => wires;

    /// <summary>Прочитать объект <c>"nodes"</c> файла графа. Не объект — пустой граф; испорченная запись пропускается.</summary>
    public static GraphFile Read(JsonElement records)
    {
        var file = new GraphFile();
        if (records.ValueKind != JsonValueKind.Object)
            return file;
        foreach (var record in records.EnumerateObject())
        {
            if (record.Value.ValueKind != JsonValueKind.Object)
                continue;
            string type = new ComponentReader(record.Value).Text("type", "");
            if (type != "link")
                file.nodes.Add(new GraphFileNode(record.Name, type, record.Value));
            else if (End(record.Value, "from") is var (fromNode, output) && End(record.Value, "to") is var (toNode, input))
                file.wires.Add(new GraphFileWire(record.Name, fromNode, output, toNode, input) { Record = record.Value });
        }
        return file;
    }

    private HashSet<string>? bends;
    private Dictionary<string, GraphFileWire>? intoBend;

    /// <summary>
    /// Тот же граф без того, что только для глаз (её 11.12, «порядок в большом графе»): рамки (Comment) и перегибы проводов
    /// (Reroute) уходят, провод из перегиба становится проводом из того, что пришло в перегиб (и через цепочку перегибов).
    /// В перегиб приходит один провод: если их несколько, берётся последний в файле.
    /// </summary>
    public GraphFile WithoutLooks()
    {
        var looks = nodes.Where(node => node.Type is "Reroute" or "Comment").Select(node => node.Id).ToHashSet();
        var plain = new GraphFile();
        plain.nodes.AddRange(nodes.Where(node => !looks.Contains(node.Id)));
        foreach (var wire in wires.Where(wire => !looks.Contains(wire.ToNode)))
            if (FromSource(wire) is { } source)
                plain.wires.Add(source);
        return plain;
    }

    /// <summary>
    /// Тот же провод, но от настоящего источника: назад через перегибы. Годится и для провода, который идёт в перегиб
    /// («Логика» показывает значение на каждом отрезке). null — перегиб ни к чему не подключён или перегибы по кругу.
    /// </summary>
    public GraphFileWire? FromSource(GraphFileWire wire)
    {
        bends ??= nodes.Where(node => node.Type == "Reroute").Select(node => node.Id).ToHashSet();
        intoBend ??= wires.Where(into => bends.Contains(into.ToNode) && into.Input == "In").GroupBy(into => into.ToNode).ToDictionary(group => group.Key, group => group.Last());
        var source = wire;
        for (int hops = 0; bends.Contains(source.FromNode); hops++)
        {
            if (hops >= MostBends || !intoBend.TryGetValue(source.FromNode, out var before))
                return null;
            source = before;
        }
        return wire with { FromNode = source.FromNode, Output = source.Output };
    }

    private static (string Node, string Port)? End(JsonElement link, string name)
    {
        bool fits = link.TryGetProperty(name, out var end)
                 && end.ValueKind == JsonValueKind.Array
                 && end.GetArrayLength() == 2
                 && end[0].ValueKind == JsonValueKind.String
                 && end[1].ValueKind == JsonValueKind.String;
        return fits ? (end[0].GetString()!, end[1].GetString()!) : null;
    }
}

/// <summary>Узел в файле графа: id, вид и вся запись (место — "x", "y", поля — "values").</summary>
public sealed record GraphFileNode(string Id, string Type, JsonElement Record)
{
    /// <summary>Поля узла из "values".</summary>
    public ComponentReader Values => new(Record.TryGetProperty("values", out var values) ? values : default);
}

/// <summary>Провод в файле графа: его id и из выхода одного узла во вход другого; поля провода — "values" записи.</summary>
public sealed record GraphFileWire(string Id, string FromNode, string Output, string ToNode, string Input)
{
    /// <summary>Вся запись провода.</summary>
    public JsonElement Record { get; init; }

    /// <summary>Поля провода из "values".</summary>
    public ComponentReader Values => new(Record.ValueKind == JsonValueKind.Object && Record.TryGetProperty("values", out var values) ? values : default);
}
