using System.Text.Json.Nodes;

namespace PG.Editor.Core;

/// <summary>
/// «Свернуть в метод», как Collapse to Function в Unreal (перенос с editor core/logic/collapse.py; её 11.12). Выделенные узлы
/// становятся телом нового метода: узел Method перед ними, на их месте в цепочке — Call. Белый провод, входивший в выделенное,
/// входит в Call; выходивший — выходит из Call.Then. Значение снаружи становится параметром. Всё — одной правкой документа.
/// Нельзя (ключ перевода, ничего не меняется): больше одного входа или выхода белым проводом, событие внутри, значение наружу.
/// </summary>
public sealed class LogicCollapse(SchemaRules rules, LogicPorts ports)
{
    private static readonly Dictionary<string, string> TypeOf = new()
        { ["float"] = "float", ["bool"] = "bool", ["string"] = "Text", ["vector3"] = "Vector3", ["color"] = "Color", ["object"] = "Object", ["array"] = "Object[]" };

    private static (string Node, string Port) End(JsonNode? e) => ((string)e![0]!, (string)e[1]!);

    /// <summary>(правки документа, "") или ({}, ключ причины).</summary>
    public (Dictionary<string, JsonObject?> Changes, string Reason) Collapse(JsonObject items, IEnumerable<string> chosen, string name)
    {
        var nodes = chosen.Where(i => items[i] is JsonObject v && Records.Text(v["type"]) != "link").Distinct().ToList();
        if (nodes.Count == 0) return ([], "logic.collapse_nothing");
        // событие отмечено строкой («update», «method»…): как у Python — есть и не пусто
        if (nodes.Any(i => rules.Node("logic", (string)items[i]!["type"]!)?["event"] is JsonValue e && e.GetValueKind() switch
            {
                System.Text.Json.JsonValueKind.String => ((string)e!).Length > 0, System.Text.Json.JsonValueKind.True => true, System.Text.Json.JsonValueKind.Number => Section.Number(e) != 0, _ => false,
            })) return ([], "logic.collapse_events");
        var set = nodes.ToHashSet();
        var file = Records.Text(items[nodes[0]]!["file"]) ?? "";
        var links = items.Where(e => Records.Text(e.Value!["type"]) == "link" && (Records.Text(e.Value["file"]) ?? "") == file).ToList();
        bool Flow((string Node, string Port) end, bool output)
        {
            var (ins, outs) = ports.Ports("logic", items[end.Node]!.Map(), items);
            return Records.Text((output ? outs : ins)[end.Port]) == "flow";
        }
        var into = links.Where(e => set.Contains(End(e.Value!["to"]).Node) && !set.Contains(End(e.Value["from"]).Node)).ToList();
        var outward = links.Where(e => set.Contains(End(e.Value!["from"]).Node) && !set.Contains(End(e.Value["to"]).Node)).ToList();
        var enter = into.Where(e => Flow(End(e.Value!["to"]), false)).ToList();
        var leave = outward.Where(e => Flow(End(e.Value!["from"]), true)).ToList();
        if (enter.Select(e => End(e.Value!["to"])).Distinct().Count() > 1) return ([], "logic.collapse_entries");
        if (leave.Select(e => End(e.Value!["from"])).Distinct().Count() > 1) return ([], "logic.collapse_exits");
        if (outward.Count != leave.Count) return ([], "logic.collapse_values_out");
        var values = into.Where(e => !enter.Contains(e)).ToList();
        return (Build(items, nodes, ComponentRename.NameOf(name), file, enter, leave, values), "");
    }

    private Dictionary<string, JsonObject?> Build(JsonObject items, List<string> nodes, string name, string file,
        List<KeyValuePair<string, JsonNode?>> enter, List<KeyValuePair<string, JsonNode?>> leave, List<KeyValuePair<string, JsonNode?>> values)
    {
        JsonObject Mark(JsonObject o)
        {
            if (file.Length > 0) o["file"] = file;
            return o;
        }
        double N(JsonNode? n) => Section.Number(n)!.Value;
        var xs = nodes.Select(i => items[i]!["x"]!).ToList();
        var ys = nodes.Select(i => items[i]!["y"]!).ToList();
        double left = xs.Min(N), top = ys.Min(N), right = xs.Max(N) + 200, bottom = ys.Max(N) + 120;
        string method = Document.NewId(), call = Document.NewId();
        var changes = new Dictionary<string, JsonObject?>();
        var parameters = new Dictionary<(string, string), (string Label, string Kind)>();
        JsonObject Link((string, string) a, (string, string) b) => Mark(new JsonObject { ["type"] = "link", ["from"] = new JsonArray(a.Item1, a.Item2), ["to"] = new JsonArray(b.Item1, b.Item2) });
        foreach (var (i, v) in values)                      // значение снаружи — параметр метода
        {
            var (from, to) = (End(v!["from"]), End(v["to"]));
            if (!parameters.ContainsKey(from))
            {
                var given = Records.Text(ports.Ports("logic", items[from.Node]!.Map(), items).Outputs[from.Port]);
                var wanted = Records.Text(ports.Ports("logic", items[to.Node]!.Map(), items).Inputs[to.Port]);
                var kind = given is not null && TypeOf.TryGetValue(given, out var g) ? g : wanted is not null && TypeOf.TryGetValue(wanted, out var w) ? w : "float";
                var taken = parameters.Values.Select(p => p.Label).ToHashSet();
                var label = Enumerable.Range(0, 100).Select(n => to.Port + (n == 0 ? "" : n.ToString())).First(l => !taken.Contains(l));
                parameters[from] = (label, kind);
                changes[Document.NewId()] = Link(from, (call, label));
            }
            changes[i] = null;
            changes[Document.NewId()] = Link((method, parameters[from].Label), to);
        }
        (string, string)? entry = enter.Count > 0 ? End(enter[0].Value!["to"]) : null;
        foreach (var (i, v) in enter) changes[i] = Records.With(v!.Map(), ("to", new JsonArray(call, "Do")));          // белый провод снаружи — в Call
        if (entry is { } e) changes[Document.NewId()] = Link((method, "Do"), e);
        foreach (var (i, v) in leave) changes[i] = Records.With(v!.Map(), ("from", new JsonArray(call, "Then")));     // и из выделенного — из Call.Then
        var source = enter.Count > 0 && items[End(enter[0].Value!["from"]).Node] is JsonObject s ? s : null;
        var at = source is not null ? (N(source["x"]) + 260, N(source["y"])) : (left - 300, bottom + 80);
        JsonObject Defaults(string type) => SchemaRules.DefaultsOf(rules.Node("logic", type)?["fields"] as JsonObject ?? []);
        var methodValues = Records.With(Defaults("Method"), ("Name", name),
            ("Params", new JsonArray([.. parameters.Values.Select(p => (JsonNode)new JsonObject { ["Name"] = p.Label, ["Type"] = p.Kind })])));
        changes[method] = Mark(new JsonObject { ["type"] = "Method", ["x"] = left - 260, ["y"] = top }).Let(o => o["values"] = methodValues);
        changes[call] = Mark(new JsonObject { ["type"] = "Call", ["x"] = at.Item1, ["y"] = at.Item2 }).Let(o => o["values"] = Records.With(Defaults("Call"), ("Name", name)));
        changes[Document.NewId()] = Mark(new JsonObject { ["type"] = "Comment", ["x"] = left - 290, ["y"] = top - 60 })
            .Let(o => o["values"] = Records.With(Defaults("Comment"), ("Text", name), ("Width", right - left + 330), ("Height", bottom - top + 110)));
        return changes;
    }
}

internal static class JsonObjectLet
{
    /// <summary>Дописать в объект и вернуть его (для записей, где порядок ключей важен: type, x, y, file, values).</summary>
    public static JsonObject Let(this JsonObject o, Action<JsonObject> change)
    {
        change(o);
        return o;
    }
}
