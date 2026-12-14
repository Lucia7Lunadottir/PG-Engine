using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;

namespace PG.Core;

/// <summary>Общее для Shader Graph и VFX Graph: узлы, провода, числа и вся математика. Что значат остальные узлы, решает наследник.</summary>
internal abstract class GraphCode
{
    private const int Deepest = 64;

    private readonly Dictionary<string, int> slots = [];
    private readonly Dictionary<(string, string), (string Text, int Size)> made = [];
    private readonly HashSet<string> open = [];     // кого сейчас переводим: по кругу не ходим
    private int depth, named;

    protected GraphCode(JsonElement json)
    {
        if (json.ValueKind != JsonValueKind.Object) return;
        foreach (var item in json.EnumerateObject())
        {
            if (item.Value.ValueKind != JsonValueKind.Object) continue;
            if (Kind(item.Value) != "link") Nodes[item.Name] = item.Value;
            else if (End(item.Value, "from") is { } from && End(item.Value, "to") is { } to) Wires[to] = from;
        }
        Unbend();
    }

    /// <summary>
    /// Рамки (Comment) и перегибы проводов (Reroute) — только для глаз (её 11.12, «порядок в большом графе»): провод из
    /// перегиба становится проводом из того, что пришло в перегиб (и через цепочку перегибов), сами они — долой.
    /// </summary>
    private void Unbend()
    {
        var bends = Nodes.Where(n => Kind(n.Value) == "Reroute").Select(n => n.Key).ToHashSet();
        var all = Wires.ToDictionary();                 // по снимку: провод в перегиб убирается раньше, чем по нему ищут
        foreach (var (to, from) in all)
        {
            var source = from;
            for (int hops = 0; bends.Contains(source.Node) && hops < Deepest; hops++)
                source = all.TryGetValue((source.Node, "In"), out var before) ? before : ("", "");
            if (bends.Contains(to.Node) || source.Node.Length == 0) Wires.Remove(to);
            else Wires[to] = source;
        }
        foreach (var n in Nodes.Where(n => Kind(n.Value) is "Reroute" or "Comment").Select(n => n.Key).ToList())
            Nodes.Remove(n);
    }

    protected Dictionary<string, JsonElement> Nodes { get; } = [];
    protected Dictionary<(string Node, string Port), (string Node, string Port)> Wires { get; } = [];
    protected List<GraphValue> Values { get; } = [];

    /// <summary>Строки, которые надо выполнить раньше выражения.</summary>
    protected StringBuilder Lines { get; private set; } = new();

    protected abstract int MostValues { get; }

    /// <summary>Как шейдер читает число с этим номером.</summary>
    protected abstract string ValueText(int i);

    /// <summary>Выражение для выхода узла и сколько в нём чисел.</summary>
    protected abstract (string Text, int Size) Node(string n, string port);

    /// <summary>Новый кусок кода: в нём ничего ещё не посчитано.</summary>
    protected void Begin()
    {
        Lines = new StringBuilder();
        made.Clear();
        named = 0;
    }

    protected static string Kind(JsonElement node) => new ComponentReader(node).Text("type", "");

    private static (string, string)? End(JsonElement link, string name) =>
        link.TryGetProperty(name, out var end) && end.ValueKind == JsonValueKind.Array && end.GetArrayLength() == 2
        && end[0].ValueKind == JsonValueKind.String && end[1].ValueKind == JsonValueKind.String ? (end[0].GetString()!, end[1].GetString()!) : null;

    protected ComponentReader Fields(string node) => new(Nodes[node].TryGetProperty("values", out var v) ? v : default);

    // --- провода --------------------------------------------------------------------------------
    /// <summary>Что подключено ко входу; без провода — otherwise.</summary>
    protected (string Text, int Size) Input(string node, string port, int size, string otherwise)
    {
        if (!Wires.TryGetValue((node, port), out var from) || !Nodes.ContainsKey(from.Node) || depth > Deepest || open.Contains(from.Node))
            return float.IsNaN(Fields(node).Float(port, float.NaN)) ? (otherwise, size) : (Number(node, port, 0), 1);      // число, вписанное у входа
        if (made.TryGetValue(from, out var known)) return known;
        depth++;
        open.Add(from.Node);
        var (text, own) = Node(from.Node, from.Port);
        open.Remove(from.Node);
        depth--;
        var name = $"n{named++}";
        Lines.Append(CultureInfo.InvariantCulture, $"        {Type(own)} {name} = {text};\n");
        return made[from] = (name, own);
    }

    protected string In(string node, string port, int size, string otherwise)
    {
        var (text, own) = Input(node, port, size, otherwise);
        return Fit(text, own, size);
    }

    protected static string Type(int size) => size == 1 ? "float" : $"float{size}";

    protected static string Fit(string text, int own, int wanted)
    {
        if (own == wanted) return text;
        if (own == 1) return $"{Type(wanted)}({string.Join(", ", Enumerable.Repeat(text, wanted))})";
        if (own > wanted) return $"({text}).{"xyzw"[..wanted]}";
        return $"{Type(wanted)}({text}, {string.Join(", ", Enumerable.Repeat("0", wanted - own))})";
    }

    /// <summary>Входы, которые подстраиваются друг под друга: число и цвет сложить можно.</summary>
    private (string[] Texts, int Size) Same(string node, params (string Port, string Otherwise)[] ports)
    {
        var all = ports.Select(p => Input(node, p.Port, 1, p.Otherwise)).ToArray();
        int size = all.Max(a => a.Size);
        return (all.Select(a => Fit(a.Text, a.Size, size)).ToArray(), size);
    }

    // --- числа --------------------------------------------------------------------------------------
    /// <summary>Под каким номером лежит число этого поля; −1 — такого нет.</summary>
    protected int SlotOf(string node, string field) => slots.GetValueOrDefault(node + "/" + field, -1);

    protected string Value(string node, string key, bool color, Vector4 value, string name = "")
    {
        var slot = node + "/" + key;
        if (!slots.TryGetValue(slot, out int i))
        {
            if (Values.Count >= MostValues) return "float4(0, 0, 0, 0)";
            slots[slot] = i = Values.Count;
            Values.Add(new GraphValue(name, color, value));
        }
        return ValueText(i);
    }

    protected string Number(string node, string field, float otherwise) => Value(node, field, false, new Vector4(Fields(node).Float(field, otherwise))) + ".x";

    // --- математика -----------------------------------------------------------------------------------
    /// <summary>Узлы, одинаковые во всех графах; null — этот не из них.</summary>
    protected (string Text, int Size)? Maths(string n, string port)
    {
        var kind = Kind(Nodes[n]);
        if (Binary.TryGetValue(kind, out var binary))
        {
            var (t, size) = Same(n, ("A", "0"), ("B", binary.Otherwise));
            return (string.Format(CultureInfo.InvariantCulture, binary.Code, t[0], t[1]), size);
        }
        if (Unary.TryGetValue(kind, out var unary))
        {
            var (t, size) = Same(n, ("X", "0"));
            return (string.Format(CultureInfo.InvariantCulture, unary, t[0]), size);
        }
        return kind switch
        {
            "Float" => (Value(n, "Value", false, new Vector4(Fields(n).Float("Value", 1)), Fields(n).Text("Name", "")) + ".x", 1),
            "Vector2" => ($"float2({Number(n, "X", 0)}, {Number(n, "Y", 0)})", 2),
            "Color" => (Value(n, "Color", true, new Vector4(Fields(n).Color("Color", Vector3.One), 1), Fields(n).Text("Name", "")) + ".rgb", 3),
            "Lerp" => Mixed(n),
            "Clamp" => Three(n, "clamp({0}, {1}, {2})", ("X", "0"), ("Min", "0"), ("Max", "1")),
            "Smoothstep" => Three(n, "smoothstep({0}, {1}, {2})", ("Min", "0"), ("Max", "1"), ("X", "0")),
            "MultiplyFloat" => ($"({In(n, "A", 1, "0")} * {In(n, "B", 1, "1")})", 1),
            "Dot" => ($"dot({In(n, "A", 3, "float3(0, 0, 0)")}, {In(n, "B", 3, "float3(0, 1, 0)")})", 1),
            "Cross" => ($"cross({In(n, "A", 3, "float3(0, 0, 0)")}, {In(n, "B", 3, "float3(0, 1, 0)")})", 3),
            "Length" => ($"length({In(n, "X", 3, "float3(0, 0, 0)")})", 1),
            "Distance" => ($"distance({In(n, "A", 3, "float3(0, 0, 0)")}, {In(n, "B", 3, "float3(0, 0, 0)")})", 1),
            "Split" => ($"{In(n, "X", 3, "float3(0, 0, 0)")}.{(port == "G" ? "y" : port == "B" ? "z" : "x")}", 1),
            "Combine" => port == "RG" ? ($"float2({In(n, "R", 1, "0")}, {In(n, "G", 1, "0")})", 2) : ($"float3({In(n, "R", 1, "0")}, {In(n, "G", 1, "0")}, {In(n, "B", 1, "0")})", 3),
            _ => null,
        };
    }

    private (string, int) Mixed(string n)
    {
        var t = In(n, "T", 1, "0.5f");
        var (ab, size) = Same(n, ("A", "0"), ("B", "1"));
        return ($"lerp({ab[0]}, {ab[1]}, {t})", size);
    }

    private (string, int) Three(string n, string code, params (string, string)[] ports)
    {
        var (t, size) = Same(n, ports);
        return (string.Format(CultureInfo.InvariantCulture, code, t[0], t[1], t[2]), size);
    }

    private static readonly Dictionary<string, (string Code, string Otherwise)> Binary = new()
    {
        ["Add"] = ("({0} + {1})", "0"), ["Subtract"] = ("({0} - {1})", "0"), ["Multiply"] = ("({0} * {1})", "1"),
        ["Divide"] = ("({0} / {1})", "1"), ["Power"] = ("pow(max({0}, 0.00001f), {1})", "1"), ["Min"] = ("min({0}, {1})", "0"),
        ["Max"] = ("max({0}, {1})", "0"), ["Step"] = ("step({1}, {0})", "0.5f"),
    };

    private static readonly Dictionary<string, string> Unary = new()
    {
        ["Sine"] = "sin({0})", ["Cosine"] = "cos({0})", ["Saturate"] = "saturate({0})", ["OneMinus"] = "(1.0f - {0})", ["Abs"] = "abs({0})",
        ["Floor"] = "floor({0})", ["Fraction"] = "frac({0})", ["Normalize"] = "({0} / max(length({0}), 0.00001f))", ["Negate"] = "(-{0})",
    };
}
