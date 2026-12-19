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
    private readonly List<GraphLayer> layers = [];

    /// <summary>Файл в проекте.</summary>
    public string Path { get; internal set; } = "";

    public IReadOnlyList<GraphNode> Nodes => nodes;

    public IReadOnlyList<GraphWire> Wires => wires;

    /// <summary>Слои графа по порядку (если у вида есть <see cref="GraphLayer"/>); пусто — граф без слоёв.</summary>
    public IReadOnlyList<GraphLayer> Layers => layers;

    /// <summary>Первый узел этого вида (по месту на поле: левее, потом выше); null — такого нет.</summary>
    public T? First<T>() where T : GraphNode => All<T>().FirstOrDefault();

    /// <summary>Все узлы этого вида, слева направо и сверху вниз.</summary>
    public IEnumerable<T> All<T>() where T : GraphNode => nodes.OfType<T>().OrderBy(node => node.Place.X).ThenBy(node => node.Place.Y);

    /// <summary>Узлы прямо внутри группы (вложенного графа), слева направо; null — верхний уровень.</summary>
    public IEnumerable<GraphNode> Inside(GraphNode? group) =>
        nodes.Where(node => node.InGroup == group).OrderBy(node => node.Place.X).ThenBy(node => node.Place.Y);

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

    /// <summary>
    /// Прочитать граф из файла — тем же чтением, что Shader Graph и VFX Graph (GraphFile): рамки и перегибы проводов
    /// только для глаз. Узлы неизвестных видов пропускаются (их класс удалили или переименовали).
    /// </summary>
    public static T Read<T>(string path, JsonElement file) where T : NodeGraph, new()
    {
        var graph = new T { Path = path };
        if (file.ValueKind != JsonValueKind.Object || !file.TryGetProperty("nodes", out var records))
            return graph;
        var kinds = NodeKinds(typeof(T));
        var wireKind = WireKind(typeof(T));
        var byId = new Dictionary<string, GraphNode>();
        if (file.TryGetProperty("values", out var values))
            ScriptFields.Fill(graph, new ComponentReader(values));           // поля самого графа: открытые поля класса вида
        var layersById = graph.ReadLayers(file);
        var read = GraphFile.Read(records).WithoutLooks();
        foreach (var record in read.Nodes)
            if (kinds.TryGetValue(record.Type, out var kind))
                byId[record.Id] = graph.Add(kind, record);
        foreach (var record in read.Nodes)
        {
            if (!byId.TryGetValue(record.Id, out var node))
                continue;
            var reader = new ComponentReader(record.Record);
            if (reader.Text("group", "") is { Length: > 0 } group)
                node.InGroup = byId.GetValueOrDefault(group);
            if (layersById.TryGetValue(reader.Text("layer", ""), out var layer))
            {
                node.Layer = layer;
                layer.nodes.Add(node);
            }
        }
        foreach (var wire in read.Wires)
            if (byId.TryGetValue(wire.FromNode, out var from) && byId.TryGetValue(wire.ToNode, out var to))
                graph.wires.Add(new GraphWire(from, wire.Output, to, wire.Input) { Fields = FieldsOf(wireKind, wire) });
        return graph;
    }

    /// <summary>Виды узлов графа: вложенные классы-наследники GraphNode, по имени в файле ([Node(Name = …)], иначе имя класса).</summary>
    public static Dictionary<string, Type> NodeKinds(Type graph) =>
        graph.GetNestedTypes(BindingFlags.Public).Where(type => type.IsSubclassOf(typeof(GraphNode)) && !type.IsAbstract)
             .ToDictionary(NameOf);

    /// <summary>Поля провода вида: вложенный класс-наследник WireFields; null — у проводов вида полей нет.</summary>
    public static Type? WireKind(Type graph)
    {
        var found = graph.GetNestedTypes(BindingFlags.Public).Where(type => type.IsSubclassOf(typeof(WireFields)) && !type.IsAbstract).ToList();
        if (found.Count > 1)
            throw new InvalidOperationException($"{graph.Name}: у вида графа не больше одного класса полей провода (WireFields)");
        return found.FirstOrDefault();
    }

    /// <summary>Класс слоя вида: вложенный наследник GraphLayer; null — у вида слоёв нет.</summary>
    public static Type? LayerKind(Type graph)
    {
        var found = graph.GetNestedTypes(BindingFlags.Public).Where(type => type.IsSubclassOf(typeof(GraphLayer)) && !type.IsAbstract).ToList();
        if (found.Count > 1)
            throw new InvalidOperationException($"{graph.Name}: у вида графа не больше одного класса слоя (GraphLayer)");
        return found.FirstOrDefault();
    }

    /// <summary>Слои из файла: "layers": [{"id", "name", "values"}] по порядку. {id: слой}.</summary>
    private Dictionary<string, GraphLayer> ReadLayers(JsonElement file)
    {
        var byId = new Dictionary<string, GraphLayer>();
        if (LayerKind(GetType()) is not { } kind || !file.TryGetProperty("layers", out var records) || records.ValueKind != JsonValueKind.Array)
            return byId;
        foreach (var record in records.EnumerateArray())
        {
            if (record.ValueKind != JsonValueKind.Object)
                continue;
            var reader = new ComponentReader(record);
            var layer = (GraphLayer)Activator.CreateInstance(kind)!;
            layer.Id = reader.Text("id", "");
            layer.Name = reader.Text("name", "");
            if (record.TryGetProperty("values", out var values))
                ScriptFields.Fill(layer, new ComponentReader(values));
            layers.Add(layer);
            byId[layer.Id] = layer;
        }
        return byId;
    }

    private static WireFields? FieldsOf(Type? wireKind, GraphFileWire wire)
    {
        if (wireKind is null)
            return null;
        var fields = (WireFields)Activator.CreateInstance(wireKind)!;
        ScriptFields.Fill(fields, wire.Values);
        return fields;
    }

    /// <summary>Имя узла в файле графа.</summary>
    public static string NameOf(Type node) =>
        node.GetCustomAttribute<NodeAttribute>()?.Name is { Length: > 0 } name ? name : node.Name;

    private GraphNode Add(Type kind, GraphFileNode record)
    {
        var node = (GraphNode)Activator.CreateInstance(kind)!;
        var place = new ComponentReader(record.Record);
        node.Id = record.Id;
        node.Graph = this;
        node.Place = new System.Numerics.Vector2(place.Float("x", 0), place.Float("y", 0));
        ScriptFields.Fill(node, record.Values);
        nodes.Add(node);
        return node;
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

    /// <summary>Группа (вложенный граф, узел с [Node(Look = "group")]), в которой лежит узел; null — верхний уровень.</summary>
    public GraphNode? InGroup { get; internal set; }

    /// <summary>Слой, в котором лежит узел (<see cref="GraphLayer"/>); null — у графа нет слоёв.</summary>
    public GraphLayer? Layer { get; internal set; }

    /// <summary>
    /// Куда ведёт провод из выхода этого узла; null — провода нет. Имя выхода — имя поля:
    /// <c>line.Follow(nameof(Line.Next))</c>.
    /// </summary>
    public GraphNode? Follow(string output) => Graph.Follow(this, output);

    /// <summary>Все узлы, куда ведут провода из выхода.</summary>
    public IEnumerable<GraphNode> FollowAll(string output) => Graph.FollowAll(this, output);
}

/// <summary>Провод: из выхода одного узла во вход другого. Поля провода — если у вида они есть (<see cref="WireFields"/>).</summary>
public sealed record GraphWire(GraphNode From, string Output, GraphNode To, string Input)
{
    /// <summary>Поля провода; null — у проводов вида полей нет.</summary>
    public WireFields? Fields { get; init; }

    /// <summary>Поля провода своим классом: <c>wire.As&lt;QuestGraph.Step&gt;()</c>.</summary>
    public T As<T>() where T : WireFields => (T)(Fields ?? throw new InvalidOperationException("у проводов этого графа нет полей"));
}
