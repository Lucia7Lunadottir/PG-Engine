using System.Globalization;
using System.Text.Json.Nodes;

namespace PG.LogicGraph;

/// <summary>
/// Числа и значения текстом — ровно так, как их писал прежний сборщик на Python (её 14.12: переезд на C#, собранный код
/// не должен поменяться ни на символ — это проверяет тест на образцах).
/// </summary>
public static class PyText
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>Как «{x:g}» в Python: 6 значащих цифр, без лишних нулей; очень большие и малые — с e+06, e-05.</summary>
    public static string G(double value)
    {
        if (value == 0)
            return double.IsNegative(value) ? "-0" : "0";
        if (double.IsNaN(value))
            return "nan";
        if (double.IsInfinity(value))
            return value > 0 ? "inf" : "-inf";
        string rounded = value.ToString("E5", Invariant);           // d.dddddE+xxx — 6 значащих
        int exponent = int.Parse(rounded[(rounded.IndexOf('E') + 1)..], Invariant);
        if (exponent < -4 || exponent >= 6)
        {
            string mantissa = TrimZeros(rounded[..rounded.IndexOf('E')]);
            string sign = exponent < 0 ? "-" : "+";
            return $"{mantissa}e{sign}{Math.Abs(exponent):00}";
        }
        int decimals = Math.Max(0, 5 - exponent);
        return TrimZeros(value.ToString("F" + decimals, Invariant));
    }

    private static string TrimZeros(string text) => text.Contains('.') ? text.TrimEnd('0').TrimEnd('.') : text;

    /// <summary>Как str(x) в Python для значения из JSON: True/False, 3, 2.5, 3.0, текст как есть.</summary>
    public static string Str(JsonNode? node)
    {
        if (node is null)
            return "None";
        if (node is JsonValue value)
        {
            var element = value.GetValue<System.Text.Json.JsonElement>();
            return element.ValueKind switch
            {
                System.Text.Json.JsonValueKind.String => element.GetString() ?? "",
                System.Text.Json.JsonValueKind.True => "True",
                System.Text.Json.JsonValueKind.False => "False",
                System.Text.Json.JsonValueKind.Number => Number(element.GetRawText()),
                _ => element.GetRawText(),
            };
        }
        return node.ToJsonString();
    }

    /// <summary>Число из JSON как в Python: «3» — целое, «3.0» и «1e5» — дробное (repr: 3.0, 100000.0).</summary>
    public static string Number(string raw)
    {
        if (!raw.Contains('.') && !raw.Contains('e') && !raw.Contains('E'))
            return raw;
        double value = double.Parse(raw, Invariant);
        return Repr(value);
    }

    /// <summary>repr(float) Python: кратчайшая запись; целое — с «.0»; от 1e16 и меньше 1e-4 — с экспонентой.</summary>
    public static string Repr(double value)
    {
        double size = Math.Abs(value);
        if (value == Math.Floor(value) && size < 1e16)
            return value.ToString("F0", Invariant) + ".0";
        string text = value.ToString("R", Invariant);
        if (!text.Contains('E'))
            return text;
        int at = text.IndexOf('E');
        int exponent = int.Parse(text[(at + 1)..], Invariant);
        string sign = exponent < 0 ? "-" : "+";
        return $"{text[..at]}e{sign}{Math.Abs(exponent):00}";
    }

    /// <summary>float(x) Python для значения из JSON: число, галочка (1 или 0), текст с числом.</summary>
    public static double Float(JsonNode? node)
    {
        if (node is JsonValue value)
        {
            var element = value.GetValue<System.Text.Json.JsonElement>();
            return element.ValueKind switch
            {
                System.Text.Json.JsonValueKind.Number => element.GetDouble(),
                System.Text.Json.JsonValueKind.True => 1,
                System.Text.Json.JsonValueKind.False => 0,
                System.Text.Json.JsonValueKind.String => double.Parse(element.GetString()!, Invariant),
                _ => 0,
            };
        }
        return 0;
    }

    /// <summary>Истина по-питоновски: false, 0, пустая строка, пустой список — ложь; строка «0» — истина.</summary>
    public static bool Truthy(JsonNode? node)
    {
        if (node is null)
            return false;
        if (node is JsonArray array)
            return array.Count > 0;
        if (node is JsonObject obj)
            return obj.Count > 0;
        var element = node.AsValue().GetValue<System.Text.Json.JsonElement>();
        return element.ValueKind switch
        {
            System.Text.Json.JsonValueKind.String => element.GetString()!.Length > 0,
            System.Text.Json.JsonValueKind.Number => element.GetDouble() != 0,
            System.Text.Json.JsonValueKind.True => true,
            _ => false,
        };
    }

    /// <summary>Равенство значений из JSON как в Python: 2 == 2.0, списки и словари — по содержимому.</summary>
    public static bool Same(JsonNode? a, JsonNode? b)
    {
        if (a is JsonValue va && b is JsonValue vb)
        {
            var x = va.GetValue<System.Text.Json.JsonElement>();
            var y = vb.GetValue<System.Text.Json.JsonElement>();
            bool xn = x.ValueKind is System.Text.Json.JsonValueKind.Number or System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False;
            bool yn = y.ValueKind is System.Text.Json.JsonValueKind.Number or System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False;
            if (xn && yn)
                return Float(va) == Float(vb);
            return x.ValueKind == y.ValueKind && x.GetRawText() == y.GetRawText();
        }
        if (a is JsonArray aa && b is JsonArray ab)
            return aa.Count == ab.Count && aa.Zip(ab).All(p => Same(p.First, p.Second));
        if (a is JsonObject oa && b is JsonObject ob)
            return oa.Count == ob.Count && oa.All(p => ob.ContainsKey(p.Key) && Same(p.Value, ob[p.Key]));
        return a is null && b is null;
    }
}
