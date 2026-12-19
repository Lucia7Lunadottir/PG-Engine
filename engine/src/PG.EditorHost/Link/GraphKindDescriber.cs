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
            nodes[name] = Node(node);
        return new Dictionary<string, object> { ["title"] = about.Title, ["file"] = GraphKinds.FileOf(graph), ["nodes"] = nodes };
    }

    private static Dictionary<string, object> Node(Type node)
    {
        var about = node.GetCustomAttribute<NodeAttribute>();
        var fields = node.GetFields(BindingFlags.Public | BindingFlags.Instance);
        var shown = new Dictionary<string, object>
        {
            ["title"] = about?.Title is { Length: > 0 } title ? title : node.Name,
            ["category"] = about?.Category ?? "",
            ["in"] = Ports(fields.Where(field => field.IsDefined(typeof(InputAttribute)))),
            ["out"] = Ports(fields.Where(field => field.IsDefined(typeof(OutputAttribute)))),
            ["fields"] = FieldDescriber.Fields(node, fields.Where(field => !field.IsDefined(typeof(InputAttribute)) && !field.IsDefined(typeof(OutputAttribute))), []),
        };
        if (about?.Tip is { Length: > 0 } tip) shown["tip"] = tip;
        if (about?.Label is { Length: > 0 } label) shown["label"] = label;
        var many = fields.Where(field => field.GetCustomAttribute<OutputAttribute>()?.Many == true).Select(field => field.Name).ToList();
        if (many.Count > 0) shown["many"] = many;
        return shown;
    }

    private static Dictionary<string, string> Ports(IEnumerable<FieldInfo> fields) =>
        fields.ToDictionary(field => field.Name, field => Port(field.FieldType));

    /// <summary>Тип провода — те же имена и цвета, что у «Логики».</summary>
    private static string Port(Type type) =>
        type == typeof(Flow) ? "flow"
        : type == typeof(float) || type == typeof(int) ? "float"
        : type == typeof(bool) ? "bool"
        : type == typeof(string) ? "string"
        : type == typeof(Vector3) ? "vector3"
        : type == typeof(PG.Color) ? "color"
        : type == typeof(ObjectLink) ? "object"
        : "any";
}
