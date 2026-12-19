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
                file.wires.Add(new GraphFileWire(fromNode, output, toNode, input));
        }
        return file;
    }

    /// <summary>
    /// Тот же граф без того, что только для глаз (её 11.12, «порядок в большом графе»): рамки (Comment) и перегибы проводов
    /// (Reroute) уходят, провод из перегиба становится проводом из того, что пришло в перегиб (и через цепочку перегибов).
    /// В перегиб приходит один провод: если их несколько, берётся последний в файле.
    /// </summary>
    public GraphFile WithoutLooks()
    {
        var bends = nodes.Where(node => node.Type == "Reroute").Select(node => node.Id).ToHashSet();
        var looks = nodes.Where(node => node.Type is "Reroute" or "Comment").Select(node => node.Id).ToHashSet();
        var intoBend = new Dictionary<string, GraphFileWire>();
        foreach (var wire in wires.Where(wire => bends.Contains(wire.ToNode) && wire.Input == "In"))
            intoBend[wire.ToNode] = wire;
        var plain = new GraphFile();
        plain.nodes.AddRange(nodes.Where(node => !looks.Contains(node.Id)));
        foreach (var wire in wires.Where(wire => !bends.Contains(wire.ToNode)))
            if (Source(wire, bends, intoBend) is { } source)
                plain.wires.Add(wire with { FromNode = source.FromNode, Output = source.Output });
        return plain;
    }

    /// <summary>Откуда на самом деле идёт провод: назад через перегибы; null — перегиб ни к чему не подключён или круг.</summary>
    private static GraphFileWire? Source(GraphFileWire wire, HashSet<string> bends, Dictionary<string, GraphFileWire> intoBend)
    {
        var source = wire;
        for (int hops = 0; bends.Contains(source.FromNode); hops++)
        {
            if (hops >= MostBends || !intoBend.TryGetValue(source.FromNode, out var before))
                return null;
            source = before;
        }
        return source;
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

/// <summary>Провод в файле графа: из выхода одного узла во вход другого.</summary>
public sealed record GraphFileWire(string FromNode, string Output, string ToNode, string Input);
