using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PG.Editor.Core;

/// <summary>
/// JSON так же, как пишет Python-редактор (json.dumps(indent=1, ensure_ascii=False)): файлы сцен, сохранённые C# и
/// Python, совпадают байт в байт — история git не засоряется переформатированием. Числа из файла пишутся как были
/// (1 и 1.0 — разные), новые дробные — как repr у Python (1e-05, 1.0).
/// </summary>
public static class PyJson
{
    public static string Write(JsonNode? node)
    {
        var text = new StringBuilder();
        Put(text, node, 0);
        return text.ToString();
    }

    /// <summary>В одну строку (как json.dumps без indent): для разговора строками JSON.</summary>
    public static string Line(JsonNode? node)
    {
        var text = new StringBuilder();
        Put(text, node, -1);
        return text.ToString();
    }

    private static void Put(StringBuilder text, JsonNode? node, int depth)
    {
        switch (node)
        {
            case null:
                text.Append("null");
                break;
            case JsonObject map:
                if (map.Count == 0)
                {
                    text.Append("{}");
                    break;
                }
                bool flat = depth < 0;
                text.Append(flat ? "{" : "{\n");
                bool first = true;
                foreach (var (key, value) in map)
                {
                    if (!first) text.Append(flat ? ", " : ",\n");
                    first = false;
                    if (!flat) text.Append(' ', depth + 1);
                    String(text, key);
                    text.Append(": ");
                    Put(text, value, flat ? -1 : depth + 1);
                }
                if (flat) text.Append('}');
                else text.Append('\n').Append(' ', depth).Append('}');
                break;
            case JsonArray list:
                if (list.Count == 0)
                {
                    text.Append("[]");
                    break;
                }
                bool line = depth < 0;
                text.Append(line ? "[" : "[\n");
                for (int i = 0; i < list.Count; i++)
                {
                    if (i > 0) text.Append(line ? ", " : ",\n");
                    if (!line) text.Append(' ', depth + 1);
                    Put(text, list[i], line ? -1 : depth + 1);
                }
                if (line) text.Append(']');
                else text.Append('\n').Append(' ', depth).Append(']');
                break;
            case JsonValue value:
                Value(text, value);
                break;
        }
    }

    private static void Value(StringBuilder text, JsonValue value)
    {
        if (value.TryGetValue<JsonElement>(out var element))
        {
            switch (element.ValueKind)
            {
                case JsonValueKind.String: String(text, element.GetString()!); return;
                case JsonValueKind.Number: text.Append(element.GetRawText()); return;          // как в файле
                case JsonValueKind.True: text.Append("true"); return;
                case JsonValueKind.False: text.Append("false"); return;
                default: text.Append("null"); return;
            }
        }
        if (value.TryGetValue<string>(out var s)) String(text, s);
        else if (value.TryGetValue<bool>(out var b)) text.Append(b ? "true" : "false");
        else if (value.TryGetValue<double>(out var d) && !value.TryGetValue<long>(out _)) text.Append(Float(d));
        else if (value.TryGetValue<float>(out var f) && !value.TryGetValue<long>(out _)) text.Append(Float(f));
        else text.Append(value.ToJsonString());                     // целые
    }

    /// <summary>repr(float) у Python: кратчайшая запись; целое — с .0; степень — при порядке меньше −4 или от 16.</summary>
    public static string Float(double d)
    {
        if (double.IsNaN(d)) return "NaN";
        if (double.IsInfinity(d)) return d > 0 ? "Infinity" : "-Infinity";
        if (d == 0) return double.IsNegative(d) ? "-0.0" : "0.0";
        var r = d.ToString("R", CultureInfo.InvariantCulture);       // 1E-05, 1.5, 1E+16, 123
        string sign = r.StartsWith('-') ? "-" : "";
        if (sign.Length > 0) r = r[1..];
        // разобрать на цифры и порядок, собрать по правилам Python
        int e = 0;
        int at = r.IndexOfAny(['E', 'e']);
        if (at >= 0)
        {
            e = int.Parse(r[(at + 1)..], CultureInfo.InvariantCulture);
            r = r[..at];
        }
        int dot = r.IndexOf('.');
        string digits = dot >= 0 ? r.Remove(dot, 1) : r;
        int point = (dot >= 0 ? dot : r.Length) + e;               // где стоит точка относительно digits
        int lead = digits.Length - digits.TrimStart('0').Length;
        digits = digits.Trim('0');
        point -= lead;
        if (digits.Length == 0) return sign + "0.0";
        int exponent = point - 1;
        if (exponent < -4 || exponent >= 16)
        {
            var mantissa = digits.Length > 1 ? digits[0] + "." + digits[1..] : digits;
            return $"{sign}{mantissa}e{(exponent < 0 ? "-" : "+")}{Math.Abs(exponent):00}";
        }
        if (point <= 0) return sign + "0." + new string('0', -point) + digits;
        if (point >= digits.Length) return sign + digits + new string('0', point - digits.Length) + ".0";
        return sign + digits[..point] + "." + digits[point..];
    }

    private static void String(StringBuilder text, string s)
    {
        text.Append('"');
        foreach (char c in s)
        {
            switch (c)
            {
                case '"': text.Append("\\\""); break;
                case '\\': text.Append("\\\\"); break;
                case '\n': text.Append("\\n"); break;
                case '\r': text.Append("\\r"); break;
                case '\t': text.Append("\\t"); break;
                case '\b': text.Append("\\b"); break;
                case '\f': text.Append("\\f"); break;
                default:
                    if (c < 0x20) text.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    else text.Append(c);
                    break;
            }
        }
        text.Append('"');
    }
}
