using System.Text.Json.Nodes;

namespace PG.Editor.Core;

/// <summary>
/// Что предложить в поле узла «Логики» вместо пустой строки (перенос с editor core/logic/choices.py; её 11.12: «ссылки вместо
/// текста»). У поля — "kind": "choice" и "source": откуда список: переменные и методы того же графа, компоненты, их поля,
/// методы, логики, типы, перечисления, интерфейсы, действия «Управления», сцены проекта. Писать своё всё равно можно.
/// </summary>
public sealed class LogicChoices(SchemaRules rules, LogicCatalog catalog)
{
    private static readonly string[] Arrays = ["float[]", "bool[]", "Text[]", "Vector3[]", "Object[]"];
    private static readonly string[] PortTypes = ["float", "bool", "Text", "Vector3", "Color", "Object", "float[]", "bool[]", "Text[]", "Vector3[]", "Object[]"];

    private static JsonObject Values(JsonNode? node) => node?["values"] as JsonObject ?? [];

    private static string Name(JsonNode? node) => Records.Text(Values(node)["Name"]) ?? "";

    /// <summary>Узлы того же файла графа, что и узел id.</summary>
    private static List<JsonObject> Graph(Document doc, string id)
    {
        var items = doc.Data["logic"];
        var file = Records.Text(items[id]?["file"]) ?? "";
        return [.. items.Select(e => e.Value!.Map()).Where(v => (Records.Text(v["file"]) ?? "") == file && Records.Text(v["type"]) != "link")];
    }

    /// <summary>Тип переменной — имя компонента (Director, Light…): объект сцены с таким компонентом. Свой тип проекта главнее.</summary>
    public bool IsComponentObject(string kind) =>
        rules.Knows(kind) && !(PortTypes.Contains(kind) || rules.AssetKind(kind) is not null || kind is "Event" or "Prefab" or "Transform") && !catalog.Types.ContainsKey(kind);

    /// <summary>Типы-компоненты для списка «Type» у переменной: все, кроме Transform, по алфавиту.</summary>
    public List<string> ComponentObjects() => [.. rules.ComponentNames.Where(IsComponentObject).Order(StringComparer.Ordinal)];

    private List<string> Variables(Document doc, string id, string kind) =>
        [.. Graph(doc, id).Where(v => Records.Text(v["type"]) == "Variable").Where(v =>
        {
            var t = Records.Text(Values(v)["Type"]) ?? "float";
            return kind.Length == 0 || t == kind || kind == "[]" && Arrays.Contains(t) || kind == "map" && LogicCatalog.Maps.ContainsKey(t) || kind == "struct" && catalog.Structs().Contains(t);
        }).Select(Name)];

    private List<string> Members(Document doc, string id, JsonObject values)
    {
        var kind = Graph(doc, id).Where(v => Records.Text(v["type"]) == "Variable" && Name(v) == (Records.Text(values["Name"]) ?? "\0"))
            .Select(v => Records.Text(Values(v)["Type"]) ?? "").FirstOrDefault() ?? "";
        return [.. catalog.Members(kind).Select(m => m.Name)];
    }

    private List<string> Methods(string component, string kind)
    {
        var methods = rules.Calls.FirstOrDefault(c => c.Key == component).Value ?? [];
        return [.. methods.Where(m => kind == "none" ? m.Value.Length == 0 : m.Value.Length > 0).Select(m => m.Key)];
    }

    /// <summary>Список для поля; порядок — как удобнее искать глазами, без пустых и повторов.</summary>
    public List<string> Options(string source, Document doc, string id, string? project = null)
    {
        var values = Values(doc.Data["logic"][id]);
        int colon = source.IndexOf(':');
        var (what, kind) = colon < 0 ? (source, "") : (source[..colon], source[(colon + 1)..]);
        IEnumerable<string> found = what switch
        {
            "variables" => Variables(doc, id, kind),
            "methods" => Graph(doc, id).Where(v => Records.Text(v["type"]) == "Method").Select(Name),
            "components" => rules.ComponentNames.Order(StringComparer.Ordinal),
            "fields" => rules.ComponentFields(Records.Text(values["Component"]) ?? ""),
            "callable" => rules.Calls.Select(c => c.Key).Where(c => !SchemaRules.BuiltInCalls.ContainsKey(c)).Order(StringComparer.Ordinal),
            "component_methods" => Methods(Records.Text(values["Component"]) ?? "", kind),
            "logics" => catalog.Foreign.Keys.Order(StringComparer.Ordinal),
            "foreign_methods" => catalog.Foreign.TryGetValue(Records.Text(values["Logic"]) ?? "", out var m) ? m.Keys.Order(StringComparer.Ordinal) : [],
            "types" => [.. (rules.Node("logic", "Variable")?["fields"]?["Type"]?["options"] as JsonArray ?? []).Select(o => (string)o!), .. LogicCatalog.Maps.Keys,
                        .. catalog.Enums(), .. catalog.Structs(), .. rules.AssetNames, .. ComponentObjects()],
            "value_types" => [.. kind == "none" ? ["none"] : Array.Empty<string>(), .. PortTypes, .. rules.AssetNames, .. LogicCatalog.Maps.Keys, .. catalog.Enums(), .. catalog.Structs()],
            "enums" => catalog.Enums(),
            "enum_values" => catalog.Types.TryGetValue(Records.Text(values["Type"]) ?? "", out var t) && t["values"] is JsonArray vs ? vs.Select(v => (string)v!) : [],
            "structs" => catalog.Structs(),
            "members" => Members(doc, id, values),
            "interfaces" => catalog.Interfaces.Keys.Order(StringComparer.Ordinal),
            "interface_methods" => catalog.Interfaces.TryGetValue(Records.Text(values["Interface"]) ?? "", out var face) ? face.Select(f => (string)f!["Name"]!) : [],
            "actions" => doc.Data["input"].Select(a => a.Value!.Map()).OrderBy(a => Section.Number(a["order"]) ?? 0).Select(a => Records.Text(a["name"]) ?? ""),
            "scenes" => project is null ? [] : Directory.EnumerateFiles(project, "*.pgscene", SearchOption.AllDirectories).Select(Path.GetFileNameWithoutExtension).OfType<string>().Order(StringComparer.Ordinal),
            _ => [],
        };
        return [.. found.Where(n => n.Length > 0).Distinct()];
    }
}
