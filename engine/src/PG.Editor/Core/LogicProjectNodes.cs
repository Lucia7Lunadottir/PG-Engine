using System.Text.Json.Nodes;

namespace PG.Editor.Core;

/// <summary>
/// Узлы «Логики» из C#-кода проекта (перенос с editor core/logic/project_nodes.py; её 12.12: «кастомные ноды для проекта»):
/// метод с [LogicNode] в скрипте движок описывает после сборки — здесь из описания получается обычный узел. Метод удалили,
/// а узел в графе остался — он становится «пропавшим» с кружками по своим проводам, и провода не теряются.
/// </summary>
public static class LogicProjectNodes
{
    public const string Prefix = "node:", Problems = "nodeproblems:", Missing = "Missing";

    private static readonly Dictionary<string, string> PortOf = new() { ["float"] = "float", ["int"] = "float", ["bool"] = "bool", ["Text"] = "string", ["Vector3"] = "vector3", ["Color"] = "color", ["Object"] = "object" };

    private static JsonObject? Field(string kind) => kind switch
    {
        "float" => new() { ["kind"] = "float", ["default"] = 0 }, "int" => new() { ["kind"] = "int", ["default"] = 0 }, "bool" => new() { ["kind"] = "bool", ["default"] = false },
        "Text" => new() { ["kind"] = "str", ["default"] = "" }, "Vector3" => new() { ["kind"] = "vec3", ["default"] = new JsonArray(0, 0, 0) }, "Color" => new() { ["kind"] = "color", ["default"] = "#ffffff" },
        _ => null,
    };

    public static string Port(string kind) => kind.EndsWith("[]") ? "array" : PortOf.GetValueOrDefault(kind, "float");

    /// <summary>Описание метода → узел в том же виде, что у конструкций (вызов метода напрямую: global::Bank.Pay($Who, $Sum)).</summary>
    public static JsonObject SpecOf(JsonObject about)
    {
        var parameters = about["params"]!.AsArray().Select(p => ((string)p![0]!, (string)p[1]!)).ToList();
        var returns = (string)about["returns"]!;
        var call = $"{about["call"]}({string.Join(", ", parameters.Select(p => p.Item2 == "int" ? $"(int)(${p.Item1})" : $"${p.Item1}"))})";
        var ins = new JsonObject();
        foreach (var (name, kind) in parameters) ins[name] = Port(kind);
        var fields = new JsonObject();
        foreach (var (name, kind) in parameters) if (Field(kind) is { } f) fields[name] = f;
        var spec = new JsonObject
        {
            ["category"] = Records.Text(about["category"]) is { Length: > 0 } c ? c : "Project", ["tip"] = about["tip"]?.DeepClone() ?? "", ["project"] = true, ["fields"] = fields,
        };
        if (returns == "none")
            return Records.With(spec, ("in", Records.Merge(new JsonObject { ["Do"] = "flow" }, ins)), ("out", new JsonObject { ["Then"] = "flow" }), ("code", call + ";"));
        return Records.With(spec, ("in", ins), ("out", new JsonObject { ["Result"] = Port(returns) }), ("expr", call));
    }

    /// <summary>Новая сборка рассказала, какие узлы есть в коде: прежние проектные забыть, эти — добавить.</summary>
    public static void Use(SchemaRules rules, JsonObject raw)
    {
        rules.ForgetProjectNodes();
        foreach (var (key, about) in raw)
            if (key.StartsWith(Prefix)) rules.AddLogicNode(key[Prefix.Length..], SpecOf(about!.Map()));
    }

    /// <summary>Помеченные [LogicNode], но неподходящие методы: что не так.</summary>
    public static List<string> ProblemsOf(JsonObject raw) => [.. (raw[Problems] as JsonObject ?? []).Select(p => Records.Text(p.Value) ?? p.Value?.ToJsonString() ?? "")];

    /// <summary>Узла kind нет (метод удалили): пустышка с кружками по проводам, чтобы граф открылся и провода уцелели.</summary>
    public static void Stale(SchemaRules rules, string kind, IEnumerable<string> inputs, IEnumerable<string> outputs)
    {
        static JsonObject Ports(IEnumerable<string> names)
        {
            var o = new JsonObject();
            foreach (var p in names) o[p] = p is "Do" or "Then" ? "flow" : "any";
            return o;
        }
        rules.AddLogicNode(kind, new JsonObject { ["category"] = Missing, ["missing"] = true, ["in"] = Ports(inputs), ["out"] = Ports(outputs) });
    }
}
