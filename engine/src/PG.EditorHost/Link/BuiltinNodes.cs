using System.Reflection;
using System.Text.Json;
using System.Xml.Linq;

namespace PG.EditorHost;

/// <summary>
/// Встроенные узлы «Логики» — методы с [LogicNode] в движке (PG.Game/Logic/Nodes), её решение 14.12: узлы на C#, а не
/// в JSON. Отсюда редактор узнаёт, какие они: имя, раздел, входы, значения по умолчанию, подсказка из <c>///</c>.
/// <para>
/// Несколько методов с одним именем (перегрузки) — один узел: Add(float, float), Add(Vector3, Vector3) → узел Add с
/// входами «любое». Какой из методов вызвать, решает C#, когда собирает граф.
/// </para>
/// Пишется в файл при сборке движка (<c>--nodes путь</c>, engine/build.sh): редактор читает его и без запущенного движка.
/// </summary>
public static class BuiltinNodes
{
    private const string Namespace = "PG.Logic";

    /// <summary>Описание всех встроенных узлов текстом JSON; problems — методы с [LogicNode], которые узлом стать не могут.</summary>
    public static string Describe(List<string> problems)
    {
        var assembly = typeof(LogicNodeAttribute).Assembly;
        var docs = Docs(assembly);
        var nodes = new SortedDictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
        foreach (var group in Methods(assembly).GroupBy(m => m.Name))
        {
            var overloads = group.OrderBy(m => m.MetadataToken).ToArray();     // как написаны в файле: первая — главная
            var about = About(overloads, docs, out string why);
            if (about is null)
                problems.Add($"{group.Key}: {why}");
            else
                nodes[group.Key] = about;
        }
        return JsonSerializer.Serialize(nodes, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    /// <summary>Методы узлов: public static, с [LogicNode], в пространстве PG.Logic.</summary>
    private static IEnumerable<MethodInfo> Methods(Assembly assembly) =>
        assembly.GetTypes()
            .Where(t => t.Namespace == Namespace)
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
            .Where(m => m.GetCustomAttribute<LogicNodeAttribute>() is not null);

    /// <summary>Один узел из всех методов с этим именем. null — нельзя (разное число входов, непонятный тип).</summary>
    private static Dictionary<string, object>? About(MethodInfo[] overloads, Dictionary<string, string> docs, out string why)
    {
        why = "";
        var first = overloads[0];
        var parameters = first.GetParameters();
        if (overloads.Any(m => m.GetParameters().Length != parameters.Length))
        {
            why = "у перегрузок разное число входов";
            return null;
        }
        var ports = new List<Dictionary<string, object?>>();
        for (int i = 0; i < parameters.Length; i++)
        {
            var port = Port(overloads.Select(m => m.GetParameters()[i]).ToArray(), out why);
            if (port is null)
                return null;
            ports.Add(port);
        }
        var returns = overloads.Select(m => Kind(m.ReturnType)).Distinct().ToArray();
        if (returns.Contains(null))
        {
            why = "результат такого типа узел не понимает";
            return null;
        }
        var mark = first.GetCustomAttribute<LogicNodeAttribute>()!;
        return new Dictionary<string, object>
        {
            ["call"] = $"global::{first.DeclaringType!.FullName!.Replace('+', '.')}.{first.Name}",
            ["category"] = mark.Category,
            ["tip"] = mark.Tip.Length > 0 ? mark.Tip : docs.GetValueOrDefault(DocKey(first), ""),
            ["params"] = ports,
            ["returns"] = returns.Length == 1 ? returns[0]! : "any",
            ["out"] = mark.Out,
        };
    }

    /// <summary>Вход узла: имя с большой буквы (a → A, как у прежних узлов), тип, значение по умолчанию, список выбора.</summary>
    private static Dictionary<string, object?>? Port(ParameterInfo[] same, out string why)
    {
        why = "";
        var kinds = same.Select(p => Kind(p.ParameterType)).Distinct().ToArray();
        if (kinds.Contains(null))
        {
            why = $"вход {same[0].Name}: такого типа узел не понимает";
            return null;
        }
        var main = same[0];
        string name = main.Name is { Length: > 0 } n ? char.ToUpperInvariant(n[0]) + n[1..] : "Value";
        var port = new Dictionary<string, object?>
        {
            ["name"] = name,
            ["kind"] = kinds.Length == 1 ? kinds[0] : "any",
            ["field"] = kinds[0] == "any" ? "Text" : kinds[0],      // поле на узле, пока провода нет: первой перегрузки; «любое» — текст
        };
        if (main.HasDefaultValue && main.DefaultValue is { } value and (float or int or bool or string))
            port["default"] = value;
        if (main.GetCustomAttribute<TextAreaAttribute>() is not null)
            port["lines"] = true;
        if (main.GetCustomAttribute<DefaultAttribute>() is { } given)
            port["default"] = given.Value;
        if (main.GetCustomAttribute<ChoiceAttribute>() is { } choice)
            port["options"] = choice.Options;
        if (main.GetCustomAttribute<AssetAttribute>() is { } asset)
            port["asset"] = asset.Extensions;           // файл проекта: поле на узле — выбор файла
        return port;
    }

    /// <summary>Тип C# → тип «Логики»; null — такого узлы не понимают.</summary>
    private static string? Kind(Type type) => type switch
    {
        _ when type == typeof(void) => "none",
        _ when type == typeof(float) => "float",
        _ when type == typeof(int) => "int",
        _ when type == typeof(bool) => "bool",
        _ when type == typeof(string) => "Text",
        _ when type == typeof(System.Numerics.Vector3) => "Vector3",
        _ when type == typeof(Color) => "Color",
        _ when type == typeof(ObjectLink) => "Object",
        _ when type == typeof(object) => "any",            // что угодно: «строка + число»
        { IsArray: true } when Kind(type.GetElementType()!) is { } item and not ("none" or "any") => item + "[]",
        _ => null,
    };

    /// <summary>Подсказки из <c>///</c>: файл PG.Game.xml рядом со сборкой. Нет файла — подсказок нет.</summary>
    private static Dictionary<string, string> Docs(Assembly assembly)
    {
        var found = new Dictionary<string, string>();
        string path = Path.ChangeExtension(assembly.Location, ".xml");
        if (!File.Exists(path))
            return found;
        foreach (var member in XDocument.Load(path).Descendants("member"))
            if (member.Attribute("name")?.Value is { } key && member.Element("summary") is { } summary)
                found[key] = string.Join(" ", summary.Value.Split((char[])['\n', '\r', ' '], StringSplitOptions.RemoveEmptyEntries));
        return found;
    }

    /// <summary>Как метод назван в PG.Game.xml: «M:PG.Logic.MathNodes.Add(System.Single,System.Single)».</summary>
    private static string DocKey(MethodInfo method)
    {
        var types = method.GetParameters().Select(p => p.ParameterType.FullName);
        string list = method.GetParameters().Length > 0 ? $"({string.Join(",", types)})" : "";
        return $"M:{method.DeclaringType!.FullName}.{method.Name}{list}";
    }
}
