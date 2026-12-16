using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PG.Editor.Core;

/// <summary>
/// Значение одного поля текстом: чтобы скопировать его и вставить в другое (перенос с editor core/field_text.py).
/// Поле — описание из data/generated (kind, default, min, max, options).
/// </summary>
public static partial class FieldText
{
    private const string Number = @"[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?";

    [GeneratedRegex("^" + Number + "$")]
    private static partial Regex WholeNumber();

    [GeneratedRegex(@"^(?:Vector\d)?\s*[(\[]?\s*(" + Number + @"(?:[\s,;]+" + Number + @")*)\s*[)\]]?$")]
    private static partial Regex VectorText();

    [GeneratedRegex(Number)]
    private static partial Regex AnyNumber();

    [GeneratedRegex("^#[0-9a-fA-F]{6}(?:[0-9a-fA-F]{2})?$")]
    private static partial Regex Color();

    private static bool IsInt(JsonNode? n) => n is JsonValue v && v.GetValueKind() == System.Text.Json.JsonValueKind.Number && v.ToJsonString().IndexOfAny(['.', 'e', 'E']) < 0;

    /// <summary>Как у Python: вектор — «Vector3(1, 2.5, 0.0)» (целые — по :g, дробные — repr), текст — сам, остальное — JSON.</summary>
    public static string ToText(JsonNode? value)
    {
        if (value is JsonValue v && v.TryGetValue<string>(out var s)) return s;
        if (Several.IsVector(value))
        {
            var parts = value!.AsArray().Select(n => IsInt(n) ? G(Section.Number(n)!.Value) : PyJson.Float(Section.Number(n)!.Value));
            return $"Vector{value.AsArray().Count}({string.Join(", ", parts)})";
        }
        return PyJson.Line(value);
    }

    /// <summary>f"{n:g}" у Python: шесть значащих цифр, степень — e+06.</summary>
    private static string G(double n)
    {
        var text = n.ToString("G6", CultureInfo.InvariantCulture);
        int e = text.IndexOf('E');
        if (e < 0) return text;
        int power = int.Parse(text[(e + 1)..], CultureInfo.InvariantCulture);
        return $"{text[..e]}e{(power < 0 ? "-" : "+")}{Math.Abs(power):00}";
    }

    /// <summary>Значение для этого поля или null, если текст не подходит.</summary>
    public static JsonNode? FromText(string text, JsonObject field)
    {
        text = text.Trim();
        var kind = (string?)field["kind"] ?? "";
        JsonNode? value = kind switch
        {
            "float" or "int" => ReadNumber(text, field, kind),
            "vec2" or "vec3" => ReadVector(text, kind[^1] - '0'),
            "bool" => text.ToLowerInvariant() switch { "true" => true, "false" => false, _ => null },
            "enum" => field["options"] is JsonArray o && o.Any(x => (string?)x == text) ? text : null,
            "color" => Color().IsMatch(text) ? text : null,
            "file" or "sound" => text.Length == 0 || field["options"] is JsonArray f && f.Any(x => (string?)x == Extension(text)) ? text : null,
            _ => Other(text, field),
        };
        return value is not null && Valid(value, kind, field["default"]) ? value : null;
    }

    private static string Extension(string text) => text.LastIndexOf('.') is int at && at >= 0 ? text[(at + 1)..].ToLowerInvariant() : text.ToLowerInvariant();

    private static JsonNode? ReadNumber(string text, JsonObject field, string kind)
    {
        text = text.Replace(',', '.');
        if (!WholeNumber().IsMatch(text)) return null;
        // как min(max, max(min, x)) у Python: за пределом — сам предел из описания поля, и целый остаётся целым
        JsonNode? low = field["min"] ?? JsonValue.Create(-1e6), high = field["max"] ?? JsonValue.Create(1e6);
        double x = double.Parse(text, CultureInfo.InvariantCulture);
        JsonNode atLeast = Section.Number(low)! >= x ? low!.DeepClone() : JsonValue.Create(x);          // max(min, x): из равных — первый
        JsonNode chosen = Section.Number(high)! <= Section.Number(atLeast)! ? high!.DeepClone() : atLeast;     // min(max, …): тоже
        double value = Section.Number(chosen)!.Value;
        return kind == "int" ? JsonValue.Create((long)Math.Round(value, MidpointRounding.ToEven)) : chosen;
    }

    private static JsonNode? ReadVector(string text, int size)
    {
        var found = VectorText().Match(text);
        var numbers = found.Success ? AnyNumber().Matches(found.Groups[1].Value).Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture)).ToList() : [];
        return numbers.Count == size && numbers.All(double.IsFinite) ? new JsonArray([.. numbers.Select(n => (JsonNode)n)]) : null;
    }

    private static JsonNode? Other(string text, JsonObject field)
    {
        if (field["default"] is JsonValue d && d.TryGetValue<string>(out _)) return text;
        try
        {
            return JsonNode.Parse(text) ?? JsonValue.Create<string?>(null);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    /// <summary>field_rules.valid: тип значения подходит к полю.</summary>
    private static bool Valid(JsonNode value, string kind, JsonNode? fallback)
    {
        if (kind is "vec2" or "vec3") return value is JsonArray a && a.Count == kind[^1] - '0' && a.All(n => n is JsonValue v && v.GetValueKind() == System.Text.Json.JsonValueKind.Number);
        if (kind == "list") return value is JsonArray;
        bool number = value is JsonValue nv && nv.GetValueKind() == System.Text.Json.JsonValueKind.Number;
        if (kind == "float") return number;
        return Kind(value) == Kind(fallback);
    }

    private static string Kind(JsonNode? n) => n switch
    {
        null => "none",
        JsonObject => "dict",
        JsonArray => "list",
        JsonValue v when v.GetValueKind() == System.Text.Json.JsonValueKind.String => "str",
        JsonValue v when v.GetValueKind() is System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False => "bool",
        JsonValue v when v.GetValueKind() == System.Text.Json.JsonValueKind.Number => IsInt(v) ? "int" : "float",      // как json.loads: по записи
        _ => "none",
    };
}
