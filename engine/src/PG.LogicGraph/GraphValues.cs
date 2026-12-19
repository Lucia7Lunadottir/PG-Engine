using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PG.LogicGraph;

/// <summary>
/// Значения: выражение выхода узла, вход по проводу или из поля узла. В шаблоне узла $Порт — значение входа,
/// %Поле — текст поля как есть, @ — свой у каждого узла (переменная цикла). Провод сам переводит тип: число в текст и т. п.
/// </summary>
public sealed partial class Graph
{
    /// <summary>Перевод типа на проводе: (что пришло, что нужно) → выражение C#.</summary>
    private static readonly Dictionary<(string, string), string> Convert = new()
    {
        [("float", "string")] = "PgValue.Text({0})",
        [("bool", "string")] = "PgValue.Text({0})",
        [("vector3", "string")] = "PgValue.Text({0})",
        [("object", "string")] = "PgValue.Text({0})",
        [("color", "string")] = "PgValue.Text({0})",
        [("bool", "float")] = "(({0}) ? 1f : 0f)",
        [("float", "bool")] = "(({0}) != 0f)",
        [("string", "float")] = "PgValue.Number({0})",
        [("string", "bool")] = "PgValue.Truth({0})",
        [("object", "vector3")] = "{0}.Position",
    };

    /// <summary>Какие пары типов провод переводит сам: [[что пришло, что нужно]].</summary>
    public static string[][] Conversions() => [.. Convert.Keys.Select(k => new[] { k.Item1, k.Item2 })];

    /// <summary>Значение поля узла → текст C#.</summary>
    public static string Literal(string kind, JsonNode? value)
    {
        switch (kind)
        {
            case "float" or "int":
                return PyText.G(PyText.Float(value)) + "f";
            case "bool":
                return PyText.Truthy(value) ? "true" : "false";
            case "vec3":
                var v = value as JsonArray ?? [];
                return $"new Vector3({PyText.G(PyText.Float(v[0]))}f, {PyText.G(PyText.Float(v[1]))}f, {PyText.G(PyText.Float(v[2]))}f)";
            case "color":
                return $"Color.Hex(\"{PyText.Str(value)}\")";
            case "object":
                return "self";                              // объект не указан — этот же
        }
        string escaped = PyText.Str(value).Replace("\\", "\\\\").Replace("\"", "\\\"");
        // перенос строки внутри "…" C# не соберёт: многострочный текст (Log, надпись) — через \n
        return "\"" + escaped.Replace("\r\n", "\\n").Replace("\n", "\\n").Replace("\r", "\\n").Replace("\t", "\\t") + "\"";
    }

    /// <summary>Выражение выхода port узла node; seen — через кого уже прошли (значение не может зависеть от себя).</summary>
    public string Expr(string node, string port = "", IReadOnlyList<string>? seen = null)
    {
        seen ??= [];
        if (seen.Contains(node))
        {
            Problems.Add($"{Kind(node)}: значение зависит само от себя");
            return "default";
        }
        var deeper = seen.Append(node).ToList();
        if (Stepped.Contains(node) && port is "Item" or "Index")
            return StepwiseExpr(node, port);                // цикл по шагам: элемент и номер — из полей
        if (Kind(node) == "Method" && port != "Do")
            return "arg_" + Names.NameOf(port);             // параметр своего метода
        if (Typeless(node) is { } missing)
            return missing;
        switch (Kind(node))
        {
            case "Make":
                return Make(node, deeper);
            case "Split" when Project.IsData(Project.Text(ValuesOf(node)["Type"])):
                return $"({Input(node, "Value", deeper)}).Value.{port}";        // файл данных: его поля — в Value
            case "Split":
                return $"({Input(node, "Value", deeper)}).{port}";
            case "Call" or "CallOn" when port == "Result":
                return "result_" + Names.Safe(node);        // что вернул вызов (var перед вызовом)
        }
        var spec = Spec(node);
        string template = (spec["outs"] as JsonObject)?[port] is { } own && PyText.Truthy(own) ? Project.Text(own)
            : spec.ContainsKey("expr") ? Project.Text(spec["expr"]) : "default";
        return Fill(template, node, deeper);
    }

    /// <summary>Своя структура из полей (свои типы «Логики»).</summary>
    private string Make(string node, List<string> seen)
    {
        string type = Project.Text(ValuesOf(node)["Type"]);
        var ints = Project.Members(type).Where(m => m.Type == "int").Select(m => m.Name).ToHashSet();
        var parts = PortsOf(node).In.Where(p => Into(node, p.Key) is not null)
            .Select(p => $"{p.Key} = {(ints.Contains(p.Key) ? $"(int)({Input(node, p.Key, seen)})" : Input(node, p.Key, seen))}");
        return $"new {Project.Clean(type)} {{ {string.Join(", ", parts)} }}";
    }

    [GeneratedRegex(@"%(\w+)")]
    private static partial Regex FieldMark();

    [GeneratedRegex(@"\$(\w+)")]
    private static partial Regex InputMark();

    /// <summary>Шаблон узла → код: @ — номер узла, %Поле — текст поля, $Порт — значение входа.</summary>
    public string Fill(string template, string node, IReadOnlyList<string>? seen = null)
    {
        var values = ValuesOf(node);
        template = template.Replace("@", Names.Safe(node));
        string text = FieldMark().Replace(template, m => FieldText(values, m, template));
        return InputMark().Replace(text, m => Input(node, m.Groups[1].Value, seen));
    }

    /// <summary>
    /// %Поле: в кавычках — текст как есть; в коде — имя C#, очищенное так же, как у объявления (её 12.12: переменная
    /// «Target Distance» объявлялась TargetDistance, а читалась «Target Distance» — C# не собирался).
    /// </summary>
    private static string FieldText(JsonObject values, Match m, string whole)
    {
        string name = m.Groups[1].Value;
        var value = values[name];
        bool quoted = whole[..m.Index].Count(c => c == '"') % 2 == 1;
        bool isText = value is JsonValue v && v.TryGetValue<string>(out _);
        string text = value is null ? "" : PyText.Str(value);
        if (quoted || !isText || text.Length == 0 || name == "Op")
            return text;
        return Names.NameOf(text);
    }
}
