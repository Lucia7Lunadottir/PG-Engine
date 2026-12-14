using System.Text.Json.Nodes;

namespace PG.LogicGraph;

/// <summary>Провод: из выхода (узел, порт) во вход (узел, порт).</summary>
public sealed record Wire(string Id, string FromNode, string FromPort, string ToNode, string ToPort);

/// <summary>Узлы графа по порядку (без проводов) и провода отдельно — как их держал прежний сборщик.</summary>
public sealed class Nodes
{
    public Nodes(JsonObject all)
    {
        foreach (var (id, value) in all)
        {
            if (value is not JsonObject node)
                continue;
            if (Project.Text(node["type"]) == "link")
            {
                var from = node["from"] as JsonArray;
                var to = node["to"] as JsonArray;
                if (from is { Count: 2 } && to is { Count: 2 })
                    Wires.Add(new Wire(id, PyText.Str(from[0]), PyText.Str(from[1]), PyText.Str(to[0]), PyText.Str(to[1])));
            }
            else
                All.Add(new KeyValuePair<string, JsonObject>(id, node));
        }
        foreach (var (id, node) in All)
            byId[id] = node;
    }

    private readonly Dictionary<string, JsonObject> byId = [];

    /// <summary>Узлы по порядку в файле.</summary>
    public List<KeyValuePair<string, JsonObject>> All { get; } = [];

    /// <summary>Провода по порядку в файле.</summary>
    public List<Wire> Wires { get; } = [];

    public bool Has(string id) => byId.ContainsKey(id);

    public JsonObject this[string id] => byId[id];

    public IEnumerable<string> Ids => All.Select(p => p.Key);
}
