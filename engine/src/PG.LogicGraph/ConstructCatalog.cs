using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PG.LogicGraph;

/// <summary>
/// Все узлы-конструкции (поля Construct в PG.LogicGraph/Constructs) — для редактора: тот же вид, что был в
/// data/logic_nodes.json (удалён 14.12). Пишет сборка движка (<c>--constructs</c> → data/generated/logic_constructs.json).
/// </summary>
public static class ConstructCatalog
{
    /// <summary>Имя узла → конструкция, по имени.</summary>
    public static SortedDictionary<string, Construct> All()
    {
        var found = new SortedDictionary<string, Construct>(StringComparer.Ordinal);
        foreach (var type in typeof(Construct).Assembly.GetTypes().Where(t => t.Namespace == "PG.LogicGraph.Constructs"))
            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Static))
                if (field.GetValue(null) is Construct construct)
                    found[field.Name] = construct;
        return found;
    }

    public static string Describe()
    {
        var all = new JsonObject();
        foreach (var (name, construct) in All())
            all[name] = Spec(construct);
        return all.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    /// <summary>Описание одного узла: category, in, out, fields, code…; пустое не пишется.</summary>
    public static JsonObject Spec(Construct c)
    {
        var spec = new JsonObject { ["category"] = c.Category };
        AddPorts(spec, "in", c.In);
        AddPorts(spec, "out", c.Out);
        AddPorts(spec, "outs", c.Outs);
        if (c.Fields.Count > 0)
            spec["fields"] = new JsonObject(c.Fields.Select(f => KeyValuePair.Create(f.Key, (JsonNode?)Field(f.Value))));
        foreach (var (key, text) in new[] { ("code", c.Code), ("expr", c.Expr), ("event", c.Event), ("items", c.Items), ("method", c.Method), ("branch", c.Branch), ("look", c.Look) })
            if (text is not null)
                spec[key] = text;
        if (c.Variable)
            spec["variable"] = true;
        if (c.Input)
            spec["input"] = true;
        return spec;
    }

    private static void AddPorts(JsonObject spec, string key, Dictionary<string, string> ports)
    {
        if (ports.Count > 0)
            spec[key] = new JsonObject(ports.Select(p => KeyValuePair.Create(p.Key, (JsonNode?)p.Value)));
    }

    private static JsonObject Field(Field f)
    {
        var about = new JsonObject { ["kind"] = f.Kind, ["default"] = JsonSerializer.SerializeToNode(f.Default) };
        if (f.Min is { } min)
            about["min"] = min;
        if (f.Max is { } max)
            about["max"] = max;
        if (f.Source is not null)
            about["source"] = f.Source;
        if (f.Options is not null)
            about["options"] = new JsonArray([.. f.Options.Select(o => (JsonNode?)o)]);
        if (f.Lines)
            about["lines"] = true;
        if (f.When is not null)
            about["when"] = new JsonObject(f.When.Select(w => KeyValuePair.Create(w.Key, (JsonNode?)JsonSerializer.SerializeToNode(w.Value))));
        if (f.Item is not null)
            about["item"] = new JsonObject(f.Item.Select(i => KeyValuePair.Create(i.Key, (JsonNode?)Field(i.Value))));
        if (f.Tip is not null)
            about["tip"] = f.Tip;
        return about;
    }
}
