using System.Text.Json.Nodes;

namespace PG.LogicGraph;

/// <summary>Вход узла: по проводу (с переводом типа) или из поля узла; и какого типа выход.</summary>
public sealed partial class Graph
{
    /// <summary>Значение входа: по проводу или из поля узла; объект во вход-место — его место (.Position).</summary>
    public string Input(string node, string port, IReadOnlyList<string>? seen = null)
    {
        var source = Into(node, port);
        string? wanted = PortsOf(node).In.Get(port);
        if (source is { } from)
        {
            string text = Expr(from.Node, from.Port, seen);
            string? given = OutputType(from.Node, from.Port);
            if (Kind(node) == "SetVariable" && port == "Value")       // тип того, во что кладём: число в текст — текстом
                wanted = VariableType(Project.Text(ValuesOf(node)["Name"]));
            if (wanted == "any" && given == "bool" && Kind(node) is "Add" or "Subtract" or "Multiply" or "Divide")
                wanted = "float";                                     // галочка в математике — 1 или 0
            return given is not null && wanted is not null && Convert.TryGetValue((given, wanted), out var form)
                ? string.Format(form, text) : text;
        }
        var field = (Spec(node)["fields"] as JsonObject)?[port] as JsonObject;
        if (field is null && wanted == "object")
            return "self";
        if (field is null)
        {
            Problems.Add($"{Kind(node)}.{port}: не подключено");
            return "default";
        }
        var values = ValuesOf(node);
        var value = values.ContainsKey(port) ? values[port] : field["default"];
        string literal = Literal(Project.Text(field["kind"]), value);
        return field.ContainsKey("link") && PyText.Truthy(field["link"]) ? $"new {Project.Text(field["link"])}({literal})" : literal;
    }

    /// <summary>Тип порта переменной с таким именем в графе; не нашли — «any» (без перевода).</summary>
    private string VariableType(string name)
    {
        foreach (var (_, v) in Nodes.All)
        {
            if (Project.Text(v["type"]) != "Variable" || Project.Text(Ports.Values(v)["Name"]) != name)
                continue;
            var values = Ports.Values(v);
            string kind = values.ContainsKey("Type") ? Project.Text(values["Type"]) : "float";
            return kind.EndsWith("[]", StringComparison.Ordinal) ? "any" : Project.VariablePort(kind, "any");
        }
        return "any";
    }

    /// <summary>Тип выхода; у переменной «any» — по её полю Type (переменная-объект — объект).</summary>
    public string? OutputType(string node, string port)
    {
        string? given = PortsOf(node).Out.Get(port);
        if (given == "any" && Kind(node) == "Variable")
            return Project.VariablePort(Project.Text(ValuesOf(node)["Type"]), given);
        if (Kind(node) == "Reroute")                       // перегиб — тот же тип, что пришёл в него
            return Into(node, "In") is { } source ? OutputType(source.Node, source.Port) : given;
        if (Kind(node) is "ForEach" or "GetItem" && port is "Item" or "Value")
            return ItemsOf(node);
        return given;
    }

    /// <summary>Что лежит в массиве на входе Array: объект — чтобы элемент подключался туда, где нужно место.</summary>
    public string ItemsOf(string node)
    {
        if (Into(node, "Array") is not { } source)
            return "any";
        if (Kind(source.Node) == "Variable")
        {
            string kind = Project.Text(ValuesOf(source.Node)["Type"]);
            return kind switch { "Object[]" => "object", "Vector3[]" => "vector3", _ => "any" };
        }
        var spec = Spec(source.Node);
        return spec.ContainsKey("items") ? Project.Text(spec["items"]) : "any";
    }

    /// <summary>
    /// Make, Split, FromJson, EnumValue без выбранного (или с пропавшим) типа: ошибка на узле и пустое значение, а не
    /// «new Value { }», который ломал сборку всего проекта (её 12.12).
    /// </summary>
    private string? Typeless(string node)
    {
        var field = (Spec(node)["fields"] as JsonObject)?["Type"] as JsonObject;
        string source = field is null ? "" : Project.Text(field["source"]);
        if (source is not ("structs" or "enums"))
            return null;
        string chosen = Project.Text(ValuesOf(node)["Type"]);
        if (Project.Types.ContainsKey(chosen))
            return null;
        Problems.Add(chosen.Length == 0 ? $"{Kind(node)}: не выбран тип" : $"{Kind(node)}: типа «{chosen}» нет в проекте");
        return "default";
    }
}
