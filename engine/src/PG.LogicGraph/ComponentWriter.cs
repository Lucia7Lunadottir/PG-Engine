using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PG.LogicGraph;

/// <summary>
/// Из чего состоит компонент, собранный из графа: поля-переменные, Start и Update (OnStart, OnUpdate, OnButton), касания
/// (OnTriggerEnter… — их зовёт движок) и свои методы (узел Method): они public, их можно выбрать в событии другого объекта.
/// Методы и продолжения после ожиданий — ComponentMethods.cs.
/// </summary>
public sealed partial class ComponentWriter(Graph graph, string name, JsonObject faces)
{
    private static readonly string[] Contacts = ["OnTriggerEnter", "OnTriggerStay", "OnTriggerExit", "OnCollisionEnter", "OnCollisionStay", "OnCollisionExit"];

    /// <summary>Тип переменной → (тип C#, вид значения, где в узле значение); у объекта и события значения нет.</summary>
    private static readonly Dictionary<string, (string Csharp, string? Kind, string? Slot)> Types = new()
    {
        ["float"] = ("float", "float", "Float"), ["bool"] = ("bool", "bool", "Bool"), ["Vector3"] = ("Vector3", "vec3", "Vector"),
        ["Color"] = ("Color", "color", "Color"), ["Text"] = ("string", "str", "Text"), ["Object"] = ("ObjectLink", null, null),
        ["Event"] = ("GameEvent", null, null), ["Prefab"] = ("PrefabLink", null, null), ["float[]"] = ("float[]", "array", null),
        ["bool[]"] = ("bool[]", "array", null), ["Text[]"] = ("string[]", "array", null), ["Vector3[]"] = ("Vector3[]", "array", null),
        ["Object[]"] = ("ObjectLink[]", "array", null),
    };

    private Project Project => graph.Project;

    /// <summary>Тип переменной → (тип C#, вид значения, где в узле значение). Свои типы и словари — из проекта.</summary>
    private (string Csharp, string? Kind, string? Slot) VariableType(string kind)
    {
        if (Types.TryGetValue(kind, out var known))
            return known;
        if (Project.Asset(kind) is { } asset)                 // ассет (Timeline, Scene…): поле-ссылка, в «Свойствах» — выбор файла
            return (Project.AssetLink(asset), null, null);
        if (Project.IsComponentObject(kind))                  // объект с этим компонентом
            return Types["Object"];
        if (Project.Maps.TryGetValue(kind, out var value))
            return ($"System.Collections.Generic.Dictionary<string, {Project.MemberType(value)}>", "map", null);
        if (Project.IsData(kind))                             // данные: в «Свойствах» — выбор файла .pgdata
            return (Project.Csharp(kind), null, null);
        if (Project.Types.ContainsKey(kind))                  // перечисление — в «Свойствах» объекта списком; структура — пустая
            return (Project.Clean(kind), null, null);
        return Types["float"];
    }

    /// <summary>Интерфейсы, которые обещает логика (узлы Implements); незнакомый — ошибка, а не сломанная сборка.</summary>
    private List<string> Implemented()
    {
        var names = new List<string>();
        foreach (var node in graph.Nodes.Ids.Where(i => graph.Kind(i) == "Implements"))
        {
            string face = Names.NameOf(Project.Text(graph.ValuesOf(node)["Interface"]));
            if (!faces.ContainsKey(face))
                graph.Problems.Add($"Implements {face}: нет такого интерфейса в проекте");
            else if (!names.Contains(face))
                names.Add(face);
        }
        return names;
    }

    /// <summary>Цепочка от события: сначала отметка, что событие сработало.</summary>
    private List<string> Run(string node, string port, int depth)
    {
        var body = graph.Chain(node, port, depth);
        return body.Count > 0 ? [graph.Hit(node, string.Concat(Enumerable.Repeat(Graph.Indent, depth))), .. body] : [];
    }

    private List<string> Events(string kind) => [.. graph.Nodes.Ids.Where(i => Project.Text(graph.Spec(i)["event"]) == kind)];

    /// <summary>
    /// Что метод берёт у движка — только нужное: self стоит движку поиска объекта на каждый объект в кадре
    /// (замер 10.12, 10 000 объектов: 0,99 мс с ним против 0,76 мс без, LogicSpeedTests).
    /// </summary>
    private static string Params(IEnumerable<string> body)
    {
        string text = string.Join("\n", body);
        (string Param, string Name)[] all = [("ObjectLink self", "self"), ("ref Transform transform", "transform"), ("in Time time", "time"), ("in GameInput input", "input")];
        return string.Join(", ", all.Where(p => Regex.IsMatch(text, $@"\b{p.Name}\b")).Select(p => p.Param));
    }

    /// <summary>
    /// Переменные — поля компонента: видны в «Свойствах» объекта. Одна переменная в нескольких узлах — одно поле;
    /// начальное значение — у того узла, где его поменяли (не по умолчанию).
    /// </summary>
    private List<string> Fields()
    {
        var spec = Project.Spec("Variable")["fields"] as JsonObject ?? [];
        var chosen = new Dictionary<string, (string Node, JsonObject Values, bool Changed)>();
        foreach (var node in graph.Nodes.Ids.Where(i => PyText.Truthy(graph.Spec(i)["variable"])).Order(StringComparer.Ordinal))
        {
            var v = graph.ValuesOf(node);
            string field = Names.NameOf(v.ContainsKey("Name") ? Project.Text(v["Name"]) : "Value");
            string kind = v.ContainsKey("Type") ? Project.Text(v["Type"]) : "float";
            if (chosen.TryGetValue(field, out var before) && (before.Values.ContainsKey("Type") ? Project.Text(before.Values["Type"]) : "float") != kind)
                graph.Problems.Add($"Variable {field}: в двух узлах разные типы");
            string? slot = VariableType(kind).Slot;
            bool changed = slot is not null && !PyText.Same(v.ContainsKey(slot) ? v[slot] : spec[slot]!["default"], spec[slot]!["default"]);
            if (!chosen.ContainsKey(field) || (changed && !chosen[field].Changed))
                chosen[field] = (node, v, changed);
        }
        return [.. chosen.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => FieldLine(p.Key, p.Value.Node, p.Value.Values, spec))];
    }

    private string FieldLine(string field, string node, JsonObject v, JsonObject spec)
    {
        string type = v.ContainsKey("Type") ? Project.Text(v["Type"]) : "float";
        var (csharp, kind, slot) = VariableType(type);
        string line = kind switch
        {
            null => $"    public {csharp} {field};",
            "array" => $"    public {csharp} {field} = [];",
            "map" => $"    public {csharp} {field} = new();",
            _ => $"    public {csharp} {field} = {Graph.Literal(kind, v.ContainsKey(slot!) ? v[slot!] : spec[slot!]!["default"])};",
        };
        if (kind == "map" || Project.Structs().Contains(type))          // в «Свойствах» их пока не показать — и не ругаться
            line = "    [HideInInspector] public " + line["    public ".Length..];
        if (Project.IsComponentObject(type))                            // выбор — только объекты с этим компонентом
            line = $"    [OnlyWith(\"{type}\")] public " + line["    public ".Length..];
        return $"{line} // @{node}";
    }
}
