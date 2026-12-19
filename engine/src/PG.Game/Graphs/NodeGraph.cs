using System.Reflection;
using System.Text.Json;
using PG.Core;

namespace PG;

/// <summary>
/// Граф из файла: узлы и провода между их кружками. Свой вид графа — наследник с [GraphKind]; что граф делает в игре,
/// решает он сам — обходит узлы методами ниже. В игре — через <see cref="GraphLink{T}"/>: <c>Dialogue.Value.First&lt;Start&gt;()</c>.
/// </summary>
public abstract class NodeGraph
{
    private readonly List<GraphNode> nodes = [];
    private readonly List<GraphWire> wires = [];

    /// <summary>Файл в проекте.</summary>
    public string Path { get; internal set; } = "";

    public IReadOnlyList<GraphNode> Nodes => nodes;

    public IReadOnlyList<GraphWire> Wires => wires;

    /// <summary>Первый узел этого вида (по месту на поле: левее, потом выше); null — такого нет.</summary>
    public T? First<T>() where T : GraphNode => All<T>().FirstOrDefault();

    /// <summary>Все узлы этого вида, слева направо и сверху вниз.</summary>
    public IEnumerable<T> All<T>() where T : GraphNode => nodes.OfType<T>().OrderBy(node => node.Place.X).ThenBy(node => node.Place.Y);

    /// <summary>Узел с этим id из файла; null — нет.</summary>
    public GraphNode? Find(string id) => nodes.FirstOrDefault(node => node.Id == id);

    /// <summary>Куда ведёт провод из выхода: первый узел на другом конце; null — провода нет.</summary>
    public GraphNode? Follow(GraphNode from, string output) => FollowAll(from, output).FirstOrDefault();

    /// <summary>Все узлы, куда ведут провода из этого выхода.</summary>
    public IEnumerable<GraphNode> FollowAll(GraphNode from, string output) =>
        wires.Where(wire => wire.From == from && wire.Output == output).Select(wire => wire.To);

    /// <summary>Откуда пришёл провод во вход: узел и его выход; null — вход ни к чему не подключён.</summary>
    public (GraphNode Node, string Output)? Source(GraphNode to, string input) =>
        wires.FirstOrDefault(wire => wire.To == to && wire.Input == input) is { } wire ? (wire.From, wire.Output) : null;

    /// <summary>Прочитать граф из файла. Узлы неизвестных видов пропускаются (их класс удалили или переименовали).</summary>
    public static T Read<T>(string path, JsonElement file) where T : NodeGraph, new()
    {
        var graph = new T { Path = path };
        if (file.ValueKind != JsonValueKind.Object || !file.TryGetProperty("nodes", out var records) || records.ValueKind != JsonValueKind.Object)
            return graph;
        var kinds = NodeKinds(typeof(T));
        var byId = new Dictionary<string, GraphNode>();
        foreach (var record in records.EnumerateObject())
        {
            var reader = new ComponentReader(record.Value);
            if (kinds.TryGetValue(reader.Text("type", ""), out var kind))
                byId[record.Name] = graph.Add(kind, record.Name, reader);
        }
        foreach (var record in records.EnumerateObject())
            if (Wire(record.Value, byId) is { } wire)
                graph.wires.Add(wire);
        return graph;
    }

    /// <summary>Виды узлов графа: вложенные классы-наследники GraphNode, по имени в файле ([Node(Name = …)], иначе имя класса).</summary>
    public static Dictionary<string, Type> NodeKinds(Type graph) =>
        graph.GetNestedTypes(BindingFlags.Public).Where(type => type.IsSubclassOf(typeof(GraphNode)) && !type.IsAbstract)
             .ToDictionary(NameOf);

    /// <summary>Имя узла в файле графа.</summary>
    public static string NameOf(Type node) =>
        node.GetCustomAttribute<NodeAttribute>()?.Name is { Length: > 0 } name ? name : node.Name;

    private GraphNode Add(Type kind, string id, ComponentReader reader)
    {
        var node = (GraphNode)Activator.CreateInstance(kind)!;
        node.Id = id;
        node.Graph = this;
        node.Place = new System.Numerics.Vector2(reader.Float("x", 0), reader.Float("y", 0));
        if (reader.Json("values") is { ValueKind: JsonValueKind.Object } values)
            ScriptFields.Fill(node, new ComponentReader(values));
        nodes.Add(node);
        return node;
    }

    private static GraphWire? Wire(JsonElement record, Dictionary<string, GraphNode> byId)
    {
        var reader = new ComponentReader(record);
        if (reader.Text("type", "") != "link") return null;
        if (End(reader.Json("from")) is not var (fromId, output) || End(reader.Json("to")) is not var (toId, input)) return null;
        return byId.TryGetValue(fromId, out var from) && byId.TryGetValue(toId, out var to) ? new GraphWire(from, output, to, input) : null;
    }

    private static (string Node, string Port)? End(JsonElement end)
    {
        bool fits = end.ValueKind == JsonValueKind.Array
                 && end.GetArrayLength() == 2
                 && end[0].ValueKind == JsonValueKind.String
                 && end[1].ValueKind == JsonValueKind.String;
        return fits ? (end[0].GetString()!, end[1].GetString()!) : null;
    }
}

/// <summary>Узел графа. Свой — вложенный класс графа с [Node]: кружки — поля с [Input] / [Output].</summary>
public abstract class GraphNode
{
    /// <summary>id узла в файле.</summary>
    public string Id { get; internal set; } = "";

    /// <summary>Граф, в котором лежит узел.</summary>
    public NodeGraph Graph { get; internal set; } = null!;

    /// <summary>Место на поле.</summary>
    public System.Numerics.Vector2 Place { get; internal set; }

    /// <summary>
    /// Куда ведёт провод из выхода этого узла; null — провода нет. Имя выхода — имя поля:
    /// <c>line.Follow(nameof(Line.Next))</c>.
    /// </summary>
    public GraphNode? Follow(string output) => Graph.Follow(this, output);

    /// <summary>Все узлы, куда ведут провода из выхода.</summary>
    public IEnumerable<GraphNode> FollowAll(string output) => Graph.FollowAll(this, output);
}

/// <summary>Провод: из выхода одного узла во вход другого.</summary>
public sealed record GraphWire(GraphNode From, string Output, GraphNode To, string Input);
