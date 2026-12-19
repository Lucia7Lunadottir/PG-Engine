using System.Numerics;
using System.Reflection;

namespace PG.EditorHost;

/// <summary>
/// Рассказывает редактору о своих видах графов ([GraphKind]): заголовок, расширение файла и узлы — кружки и «Свойства».
/// Встроенные виды — при сборке движка (<c>--graph-kinds</c>), виды проекта — вместе с компонентами (Describer, «graph:»).
/// </summary>
public static class GraphKindDescriber
{
    public static Dictionary<string, object> Describe(Type graph)
    {
        var about = (GraphKindAttribute)Attribute.GetCustomAttribute(graph, typeof(GraphKindAttribute))!;
        var nodes = new Dictionary<string, object>();
        foreach (var (name, node) in NodeGraph.NodeKinds(graph).OrderBy(pair => pair.Key, StringComparer.Ordinal))
            nodes[name] = Node(name, node);
        var described = new Dictionary<string, object>
        {
            ["title"] = about.Title,
            ["file"] = GraphKinds.FileOf(graph),
            ["loops"] = about.Loops,
            ["nodes"] = nodes,
        };
        if (about.Window.Length > 0)
            described["window"] = about.Window;
        if (NodeGraph.WireKind(graph) is { } wire)
            described["wire"] = Wire(wire);
        if (NodeGraph.LayerKind(graph) is { } layer)
            described["layer"] = Wire(layer);
        var own = graph.GetFields(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        if (own.Length > 0)
            described["fields"] = FieldDescriber.Fields(graph, own, []);           // поля самого графа (параметры «Аниматора»)
        return described;
    }

    /// <summary>Поля провода (<see cref="WireFields"/>) или слоя (<see cref="GraphLayer"/>): заголовок и поля — для «Свойств».</summary>
    private static Dictionary<string, object> Wire(Type wire)
    {
        var fields = wire.GetFields(BindingFlags.Public | BindingFlags.Instance);
        return new Dictionary<string, object>
        {
            ["title"] = wire.GetCustomAttribute<NodeAttribute>()?.Title is { Length: > 0 } title ? title : wire.Name,
            ["category"] = "",
            ["fields"] = FieldDescriber.Fields(wire, fields, []),
        };
    }

    private static Dictionary<string, object> Node(string name, Type node)
    {
        var about = node.GetCustomAttribute<NodeAttribute>();
        var fields = node.GetFields(BindingFlags.Public | BindingFlags.Instance);
        var inputs = fields.Where(field => field.GetCustomAttribute<InputAttribute>() is not null);
        var outputs = fields.Where(field => field.GetCustomAttribute<OutputAttribute>() is not null);
        var shown = new Dictionary<string, object>
        {
            ["title"] = about?.Title is { Length: > 0 } title ? title : name,
            ["category"] = about?.Category ?? "",
            ["in"] = Ports(inputs, field => field.GetCustomAttribute<InputAttribute>()!.Port),
            ["out"] = Ports(outputs, field => field.GetCustomAttribute<OutputAttribute>()!.Port),
            ["fields"] = FieldDescriber.Fields(node, fields.Where(HasValue), []),
        };
        if (about?.Tip is { Length: > 0 } tip) shown["tip"] = tip;
        if (about?.Label is { Length: > 0 } label) shown["label"] = label;
        if (about?.Look is { Length: > 0 } look) shown["look"] = look;
        var many = fields.Where(field => field.GetCustomAttribute<OutputAttribute>()?.Many == true).Select(field => field.Name).ToList();
        if (many.Count > 0) shown["many"] = many;
        foreach (var data in node.GetCustomAttributes<NodeDataAttribute>())
            shown[data.Key] = data.Value;
        foreach (var field in fields)
            foreach (var data in field.GetCustomAttributes<PortDataAttribute>())
                AddPortData(shown, data, field.Name);
        return shown;
    }

    /// <summary>Своё у кружка вкладки вида: {ключ: {кружок: значение}}.</summary>
    private static void AddPortData(Dictionary<string, object> shown, PortDataAttribute data, string port)
    {
        if (!shown.TryGetValue(data.Key, out var known))
            shown[data.Key] = known = new Dictionary<string, string>();
        ((Dictionary<string, string>)known)[port] = data.Value;
    }

    /// <summary>
    /// Поле видно в «Свойствах» узла: обычное поле, вход или выход со значением ([Input&lt;T&gt;], [Output&lt;T&gt;]).
    /// Просто кружок ([Input], [Output]) — нет.
    /// </summary>
    private static bool HasValue(FieldInfo field)
    {
        var input = field.GetCustomAttribute<InputAttribute>();
        var output = field.GetCustomAttribute<OutputAttribute>();
        if (input is null && output is null)
            return true;
        return input?.Port is not null || output?.Port is not null;
    }

    private static Dictionary<string, string> Ports(IEnumerable<FieldInfo> fields, Func<FieldInfo, Type?> portOf) =>
        fields.ToDictionary(field => field.Name, field => Port(portOf(field) ?? field.FieldType));

    /// <summary>Тип провода — те же имена и цвета, что у «Логики»; метки ([GraphPort]) называют себя сами.</summary>
    private static string Port(Type type) =>
        type.GetCustomAttribute<GraphPortAttribute>() is { } port ? port.Name
        : type == typeof(Flow) ? "flow"
        : type == typeof(float) || type == typeof(int) ? "float"
        : type == typeof(bool) ? "bool"
        : type == typeof(string) ? "string"
        : type == typeof(Vector3) ? "vector3"
        : type == typeof(PG.Color) ? "color"
        : type == typeof(ObjectLink) ? "object"
        : "any";
}
