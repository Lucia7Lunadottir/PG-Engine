using System.Text.Json;
using System.Text.Json.Nodes;
using PG.Core;

namespace PG.LogicGraph;

/// <summary>
/// Граф «Логики», прочитанный тем же чтением, что все графы (<see cref="GraphFile"/>, её 19.12: «единое API»):
/// узлы по порядку и провода, рамки и перегибы — только для глаз и в сборку не попадают.
/// </summary>
public sealed class Nodes
{
    private readonly Dictionary<string, JsonObject> byId = [];
    private readonly GraphFile file;

    public Nodes(JsonObject all)
    {
        file = GraphFile.Read(JsonSerializer.SerializeToElement(all));
        var plain = file.WithoutLooks();
        foreach (var node in plain.Nodes)
            if (all[node.Id] is JsonObject record)
                All.Add(new KeyValuePair<string, JsonObject>(node.Id, record));
        Wires.AddRange(plain.Wires);
        foreach (var (id, node) in All)
            byId[id] = node;
    }

    /// <summary>Узлы по порядку в файле (без рамок и перегибов).</summary>
    public List<KeyValuePair<string, JsonObject>> All { get; } = [];

    /// <summary>Провода по порядку в файле, от настоящих источников.</summary>
    public List<GraphFileWire> Wires { get; } = [];

    /// <summary>Все провода файла, и те, что идут в перегибы: значение при остановке видно на каждом отрезке.</summary>
    public IReadOnlyList<GraphFileWire> Drawn => file.Wires;

    /// <summary>Провод от настоящего источника (назад через перегибы); null — ни к чему не подключён.</summary>
    public GraphFileWire? FromSource(GraphFileWire wire) => file.FromSource(wire);

    public bool Has(string id) => byId.ContainsKey(id);

    public JsonObject this[string id] => byId[id];

    public IEnumerable<string> Ids => All.Select(p => p.Key);
}
