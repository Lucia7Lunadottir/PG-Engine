using System.Text.Json.Nodes;

namespace PG.Editor.Core;

/// <summary>
/// Кружки узла, которые зависят от его настроек (перенос с editor core/logic/ports.py): у своего метода столько выходов,
/// сколько параметров, у вызова — входов по вызываемому методу, у Make и Split — по полям структуры, у перегиба — тип
/// того, что пришло во вход. Все, кто рисует кружки, соединяет провода и собирает код, спрашивают здесь.
/// </summary>
public sealed class LogicPorts(SchemaRules rules, LogicCatalog catalog)
{
    /// <summary>Тип параметра или результата → тип кружка (ассеты — свой кружок «asset:Вид»).</summary>
    private static readonly Dictionary<string, string> Port = new()
    {
        ["float"] = "float", ["bool"] = "bool", ["Text"] = "string", ["Vector3"] = "vector3", ["Color"] = "color", ["Object"] = "object",
        ["float[]"] = "array", ["bool[]"] = "array", ["Text[]"] = "array", ["Vector3[]"] = "array", ["Object[]"] = "array",
    };

    /// <summary>Как PORT.get(kind, "any") у Python: таблица и короткие имена ассетов («Timeline» → «asset:Timeline»).</summary>
    private string PortOf(string kind) => Port.TryGetValue(kind, out var p) ? p : rules.AssetKind(kind) ?? "any";

    /// <summary>Кружок для типа параметра: целое число идёт по проводу как обычное число.</summary>
    private string ArgPort(string kind) => Port.TryGetValue(kind, out var p) ? p : rules.AssetKind(kind) ?? (kind == "int" ? "float" : "any");

    /// <summary>Параметры метода: [(имя, тип)]. Старый метод с одним Takes — один параметр Value.</summary>
    public static List<(string Name, string Type)> Params(JsonObject values)
    {
        if (values["Params"] is JsonArray rows && rows.Count > 0)
            return [.. rows.Select((r, n) => (r, n)).Where(p => p.r is JsonObject).Select(p => (
                Records.Text(p.r!["Name"]) is { Length: > 0 } name ? name : p.r!["Name"] is JsonValue v && v.GetValueKind() != System.Text.Json.JsonValueKind.String && v.ToJsonString() is var t && t is not ("0" or "false" or "null") ? t : $"Arg{p.n + 1}",
                Records.Text(p.r!["Type"]) ?? "float"))];
        var takes = values.ContainsKey("Takes") ? Records.Text(values["Takes"]) : "none";
        return takes is { Length: > 0 } and not "none" ? [("Value", takes)] : [];
    }

    /// <summary>Что метод возвращает: тип или «none».</summary>
    public static string Returns(JsonObject values) => Records.Text(values["Returns"]) is { Length: > 0 } r ? r : "none";

    private static JsonObject Values(JsonObject node) => node["values"] as JsonObject ?? [];

    /// <summary>Параметры метода, которые обещает интерфейс (узел Implements в том же графе); null — не обещан.</summary>
    private List<(string, string)>? Promised(JsonObject method, JsonObject? items)
    {
        var name = Records.Text(Values(method)["Name"]) ?? "";
        var file = Records.Text(method["file"]) ?? "";
        foreach (var (_, node) in items ?? [])
        {
            var v = node!.Map();
            if (Records.Text(v["type"]) != "Implements" || (Records.Text(v["file"]) ?? "") != file) continue;
            var face = catalog.Interfaces.GetValueOrDefault(Records.Text(Values(v)["Interface"]) ?? "") ?? [];
            if (face.FirstOrDefault(m => (string?)m!["Name"] == name) is { } found)
                return (string)found["Takes"]! != "none" ? [("Value", (string)found["Takes"]!)] : [];
        }
        return null;
    }

    /// <summary>Узел Method, который зовёт узел Call: с тем же именем, в том же файле графа.</summary>
    private static JsonObject? MethodOf(JsonObject call, JsonObject? items)
    {
        var name = Records.Text(Values(call)["Name"]) ?? "";
        var file = Records.Text(call["file"]) ?? "";
        return (items ?? []).Select(i => i.Value!.Map()).FirstOrDefault(v => Records.Text(v["type"]) == "Method" && (Records.Text(v["file"]) ?? "") == file
            && (Records.Text(Values(v)["Name"]) ?? "") == name);
    }

    /// <summary>(входы, выходы) узла: {имя: тип кружка}.</summary>
    public (JsonObject Inputs, JsonObject Outputs) Ports(string section, JsonObject data, JsonObject? items = null)
    {
        var type = (string)data["type"]!;
        var spec = rules.Node(section, type) ?? throw new KeyNotFoundException(type);
        var inputs = Records.Merge(spec["in"] as JsonObject ?? []);
        var outputs = Records.Merge(spec["out"] as JsonObject ?? []);
        if (type == "Reroute")                              // перегиб — тип того, что пришло во вход (в любом графе)
        {
            var mine = (items ?? []).Where(i => ReferenceEquals(i.Value, data)).Select(i => i.Key).ToHashSet();
            var came = (items ?? []).Select(i => i.Value!.Map()).FirstOrDefault(v => Records.Text(v["type"]) == "link" && v["to"] is JsonArray to && mine.Contains((string)to[0]!) && (string?)to[1] == "In")?["from"];
            if (came is JsonArray from && items!.ContainsKey((string)from[0]!))
            {
                var kind = Records.Text(Ports(section, items[(string)from[0]!]!.Map(), items).Outputs[(string)from[1]!]) ?? "wire";
                inputs = new JsonObject { ["In"] = kind };
                outputs = new JsonObject { ["Out"] = kind };
            }
            return (inputs, outputs);
        }
        if (section != "logic") return (inputs, outputs);
        var values = Values(data);
        switch (type)
        {
            case "Method":
                outputs = new JsonObject { ["Do"] = "flow" };
                foreach (var (name, t) in Promised(data, items) ?? Params(values)) outputs[name] = PortOf(t);
                break;
            case "CallOn":                                  // метод чужого объекта: кружки — по его логике
                var (args, result) = catalog.Foreign.TryGetValue(Records.Text(values["Logic"]) ?? "", out var methods)
                    && methods.TryGetValue(Records.Text(values["Method"]) ?? "", out var m) ? (m.Args, m.Result) : ([], "none");
                inputs = new JsonObject { ["Do"] = "flow", ["Target"] = "object" };
                foreach (var (name, t) in args) inputs[name] = ArgPort(t);
                outputs = new JsonObject { ["Then"] = "flow" };
                if (result != "none") outputs["Result"] = ArgPort(result);
                break;
            case "Make" or "Split":                         // своя структура: кружок на каждое её поле
                var own = new JsonObject();
                foreach (var (name, t) in catalog.Members(Records.Text(values["Type"]) ?? "")) own[name] = t == "int" ? "float" : PortOf(t);
                (inputs, outputs) = type == "Make" ? (own, new JsonObject { ["Value"] = "any" }) : (new JsonObject { ["Value"] = "any" }, own);
                break;
            case "Call":
                var method = MethodOf(data, items);
                var mineValues = method is null ? [] : Values(method);
                inputs = new JsonObject { ["Do"] = "flow" };
                foreach (var (name, t) in (method is null ? null : Promised(method, items)) ?? Params(mineValues)) inputs[name] = PortOf(t);
                outputs = new JsonObject { ["Then"] = "flow" };
                if (Returns(mineValues) != "none") outputs["Result"] = PortOf(Returns(mineValues));
                break;
        }
        return (inputs, outputs);
    }
}
