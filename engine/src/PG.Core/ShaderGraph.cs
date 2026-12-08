using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PG.Core;

/// <summary>Значение, которое материал может поменять: число, цвет или картинка с именем.</summary>
public readonly record struct GraphValue(string Name, bool IsColor, Vector4 Value);

/// <summary>
/// Shader Graph, переведённый в код. Sources — тело шейдера на каждый подключённый вход Surface. Числа и картинки
/// лежат отдельно: когда их крутят, шейдер не собирается заново. Id одинаков у графов, отличающихся только числами.
/// </summary>
public sealed record ShaderGraph(string Id, IReadOnlyDictionary<string, string> Sources, IReadOnlyList<GraphValue> Values, IReadOnlyList<GraphPicture> Pictures, ComponentReader Surface)
{
    /// <summary>Примерно сколько света даёт вход Emission: для отражённого света. Числа — уже с правками материала.</summary>
    public Func<Vector3[], Vector3> Glow { get; init; } = _ => Vector3.Zero;

    /// <summary>Файл прежнего формата: в нём сила свечения 0 при подведённом проводе значила «как есть».</summary>
    public bool Old { get; init; }

    public const int Format = 2;

    /// <summary>Сдвиг вершин: волны, ветер. Считается раньше остального, в другом месте видеокарты.</summary>
    public const string Offset = "VertexOffset";

    public const int MostValues = 64, MostPictures = 8;

    /// <summary>null — в графе нет Surface.</summary>
    public static ShaderGraph? Read(JsonElement nodes) => new GraphWriter(nodes).Write();
}

/// <summary>Картинка графа. Linear — в ней не цвет, а данные: карта нормалей.</summary>
public readonly record struct GraphPicture(string Name, string File, bool Linear);

/// <summary>Переводит узлы графа в выражения шейдера.</summary>
internal sealed class GraphWriter
{
    private const int Deepest = 64;

    private static readonly Dictionary<string, int> Outputs = new()
    {
        ["Color"] = 3, ["Normal"] = 3, ["Metallic"] = 1, ["Roughness"] = 1, ["Emission"] = 3, ["Alpha"] = 1, [ShaderGraph.Offset] = 3,
    };

    private readonly Dictionary<string, JsonElement> nodes = [];
    private readonly Dictionary<(string Node, string Port), (string Node, string Port)> wires = [];
    private readonly List<GraphValue> values = [];
    private readonly List<GraphPicture> pictures = [];
    private readonly Dictionary<string, int> slots = [], pictureSlots = [];
    private readonly Dictionary<(string, string), (string Text, int Size)> made = [];
    private StringBuilder lines = new();
    private readonly HashSet<string> open = [];     // кого сейчас переводим: по кругу не ходим
    private int depth, named;
    private bool vertex, transparent;

    /// <summary>Можно ли смотреть, что нарисовано позади.</summary>
    private bool Screen => transparent && !vertex;

    public GraphWriter(JsonElement json)
    {
        if (json.ValueKind != JsonValueKind.Object) return;
        foreach (var item in json.EnumerateObject())
        {
            if (item.Value.ValueKind != JsonValueKind.Object) continue;
            if (Kind(item.Value) != "link") nodes[item.Name] = item.Value;
            else if (End(item.Value, "from") is { } from && End(item.Value, "to") is { } to) wires[to] = from;
        }
    }

    private static string Kind(JsonElement node) => new ComponentReader(node).Text("type", "");

    private static (string, string)? End(JsonElement link, string name) =>
        link.TryGetProperty(name, out var end) && end.ValueKind == JsonValueKind.Array && end.GetArrayLength() == 2
        && end[0].ValueKind == JsonValueKind.String && end[1].ValueKind == JsonValueKind.String ? (end[0].GetString()!, end[1].GetString()!) : null;

    public ShaderGraph? Write()
    {
        var root = nodes.Where(n => Kind(n.Value) == "Surface").Select(n => n.Key).Order(StringComparer.Ordinal).FirstOrDefault();
        if (root is null) return null;
        transparent = Fields(root).Text("Blend", "") == "Transparent";
        var sources = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (port, size) in Outputs)
        {
            // прозрачность едет вместе с цветом: по ней вырезаются дырки
            bool alpha = port is "Color" or "Emission" && wires.ContainsKey((root, "Alpha"));
            if (!wires.ContainsKey((root, port)) && !(alpha && port == "Color")) continue;
            lines = new StringBuilder();
            made.Clear();
            named = 0;
            vertex = port == ShaderGraph.Offset;
            var text = In(root, port, size, port == "Color" ? "float3(1, 1, 1)" : Fit("0", 1, size));
            if (port == "Roughness") text = $"(1.0f - saturate({text}))";
            var a = alpha ? In(root, "Alpha", 1, "1") : "1";
            // Stride сам переводит нормаль из 0…1 в −1…1
            if (vertex)
            {
                sources[port] = $"{lines}        return {text};\n";
                continue;
            }
            var full = size == 1 ? $"float4({text}, 0, 0, 1)" : port == "Normal" ? $"float4({text} * 0.5f + 0.5f, 1)" : $"float4({text}, {a})";
            sources[port] = $"{lines}        return {full};\n";
        }
        var all = string.Concat(sources.Select(s => s.Key + s.Value));
        var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(all)))[..16];
        return new ShaderGraph(id, sources, values, pictures, Fields(root)) { Glow = now => wires.TryGetValue((root, "Emission"), out var from) ? Guess(from.Node, now, 0) : Vector3.Zero };
    }

    private ComponentReader Fields(string node) => new(nodes[node].TryGetProperty("values", out var v) ? v : default);

    // --- провода --------------------------------------------------------------------------------
    /// <summary>Что подключено ко входу; без провода — otherwise.</summary>
    private (string Text, int Size) Input(string node, string port, int size, string otherwise)
    {
        if (!wires.TryGetValue((node, port), out var from) || !nodes.ContainsKey(from.Node) || depth > Deepest || open.Contains(from.Node))
            return float.IsNaN(Fields(node).Float(port, float.NaN)) ? (otherwise, size) : (Number(node, port, 0), 1);      // число, вписанное у входа
        if (made.TryGetValue(from, out var known)) return known;
        depth++;
        open.Add(from.Node);
        var (text, own) = Node(from.Node, from.Port);
        open.Remove(from.Node);
        depth--;
        var name = $"n{named++}";
        lines.Append(CultureInfo.InvariantCulture, $"        {Type(own)} {name} = {text};\n");
        return made[from] = (name, own);
    }

    private string In(string node, string port, int size, string otherwise)
    {
        var (text, own) = Input(node, port, size, otherwise);
        return Fit(text, own, size);
    }

    private static string Type(int size) => size == 1 ? "float" : $"float{size}";

    private static string Fit(string text, int own, int wanted)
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

    // --- числа и картинки ---------------------------------------------------------------------------
    private string Value(string node, string key, bool color, Vector4 value, string name = "")
    {
        var slot = node + "/" + key;
        if (!slots.TryGetValue(slot, out int i))
        {
            if (values.Count >= ShaderGraph.MostValues) return "float4(0, 0, 0, 0)";
            slots[slot] = i = values.Count;
            values.Add(new GraphValue(name, color, value));
        }
        return $"PgValues[{i}]";
    }

    private string Number(string node, string field, float otherwise) => Value(node, field, false, new Vector4(Fields(node).Float(field, otherwise))) + ".x";

    /// <summary>Номер картинки, подключённой к узлу; null — не подключена.</summary>
    private int? Picture(string node, bool linear)
    {
        if (!wires.TryGetValue((node, "Texture"), out var from) || !nodes.TryGetValue(from.Node, out var json) || Kind(json) != "Texture") return null;
        var key = from.Node + (linear ? "/data" : "");
        if (pictureSlots.TryGetValue(key, out int i)) return i;
        if (pictures.Count >= ShaderGraph.MostPictures) return null;
        pictures.Add(new GraphPicture(Fields(from.Node).Text("Name", ""), Fields(from.Node).Text("File", ""), linear));
        return pictureSlots[key] = pictures.Count - 1;
    }

    private string Sample(string node, bool linear) =>
        Picture(node, linear) is { } i ? vertex ? $"PgPicture{i}.SampleLevel(LinearRepeatSampler, {Uv(node)}, 0)" : $"PgPicture{i}.Sample(LinearRepeatSampler, {Uv(node)})" : linear ? "float4(0.5f, 0.5f, 1, 1)" : "float4(1, 1, 1, 1)";

    private string Uv(string node) => In(node, "UV", 2, "streams.TexCoord");

    // --- узлы -------------------------------------------------------------------------------------------
    private (string Text, int Size) Node(string n, string port)
    {
        var kind = Kind(nodes[n]);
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
            "Time" => ("PgClock.x", 1),
            "UV" => ("streams.TexCoord", 2),
            "WorldPosition" => ("streams.PositionWS.xyz", 3),
            "WorldNormal" => (vertex ? "PgVertexNormal()" : "streams.normalWS", 3),
            "ViewDirection" => ("normalize(Eye.xyz - streams.PositionWS.xyz)", 3),
            "SampleTexture" => port == "Alpha" ? (Sample(n, false) + ".a", 1) : (Sample(n, false) + ".rgb", 3),
            "SampleNormal" => ($"PgBump({Sample(n, true)}, {In(n, "Strength", 1, "1")})", 3),
            "Tiling" => ($"({Uv(n)} * float2({In(n, "X", 1, "1")}, {In(n, "Y", 1, "1")}) + float2({In(n, "ScrollX", 1, "0")}, {In(n, "ScrollY", 1, "0")}) * PgClock.x)", 2),
            "Lerp" => Mixed(n),
            "Clamp" => Three(n, "clamp({0}, {1}, {2})", ("X", "0"), ("Min", "0"), ("Max", "1")),
            "Smoothstep" => Three(n, "smoothstep({0}, {1}, {2})", ("Min", "0"), ("Max", "1"), ("X", "0")),
            "MultiplyFloat" => ($"({In(n, "A", 1, "0")} * {In(n, "B", 1, "1")})", 1),
            "Dot" => ($"dot({In(n, "A", 3, "float3(0, 0, 0)")}, {In(n, "B", 3, "float3(0, 1, 0)")})", 1),
            "Length" => ($"length({In(n, "X", 3, "float3(0, 0, 0)")})", 1),
            "Distance" => ($"distance({In(n, "A", 3, "float3(0, 0, 0)")}, {In(n, "B", 3, "float3(0, 0, 0)")})", 1),
            "Split" => ($"{In(n, "X", 3, "float3(0, 0, 0)")}.{(port == "G" ? "y" : port == "B" ? "z" : "x")}", 1),
            "Combine" => port == "RG" ? ($"float2({In(n, "R", 1, "0")}, {In(n, "G", 1, "0")})", 2) : ($"float3({In(n, "R", 1, "0")}, {In(n, "G", 1, "0")}, {In(n, "B", 1, "0")})", 3),
            "Parallax" => (vertex || Picture(n, true) is not { } heights ? Uv(n) : $"PgParallax(PgPicture{heights}, {Uv(n)}, {In(n, "Depth", 1, "0.1f")}, {In(n, "Steps", 1, "24")})", 2),
            "Refraction" => (vertex ? Uv(n) : $"PgInside({Uv(n)}, {In(n, "Depth", 1, "0.05f")}, {In(n, "IOR", 1, "1.33f")})", 2),
            "InstanceData" => port switch
            {
                "RGB" => (vertex ? "float3(0, 0, 0)" : "streams.PgData.xyz", 3),
                _ => (vertex ? "0" : $"streams.PgData.{port.ToLowerInvariant()}", 1),
            },
            "SceneColor" => (Screen ? $"PgBehind({In(n, "Shift", 2, "float2(0, 0)")})" : "float3(0, 0, 0)", 3),
            "SceneDepth" => (Screen ? "PgThickness()" : "0", 1),
            "Noise" => ($"PgFractal({Uv(n)} * {In(n, "Scale", 1, "10")}, {In(n, "Detail", 1, "1")}, {In(n, "Roughness", 1, "0.5f")}, {In(n, "Contrast", 1, "1")})", 1),
            "Voronoi" => ($"PgVoronoi({Uv(n)} * {In(n, "Scale", 1, "5")}, {In(n, "Randomness", 1, "1")})", 1),
            "Checker" => ($"PgChecker({Uv(n)} * {In(n, "Scale", 1, "4")})", 1),
            "Fresnel" => (vertex ? "0" : $"PgFresnel({In(n, "Power", 1, "3")})", 1),
            _ => ("0", 1),
        };
    }

    /// <summary>Цвет узла на глаз: числа и цвета считаем честно, узоры и картинки принимаем за серые.</summary>
    private Vector3 Guess(string n, Vector3[] now, int deep)
    {
        if (deep > 16 || !nodes.TryGetValue(n, out var json)) return Vector3.Zero;
        Vector3 Slot(string field, float usual) => slots.TryGetValue(n + "/" + field, out int i) && i < now.Length ? now[i] : new Vector3(Fields(n).Float(field, usual));
        Vector3 Arg(string port, float usual) => wires.TryGetValue((n, port), out var from) ? Guess(from.Node, now, deep + 1) : Slot(port, usual);
        return Kind(json) switch
        {
            "Color" => Slot("Color", 1), "Float" => Slot("Value", 1),
            "Multiply" or "MultiplyFloat" => Arg("A", 1) * Arg("B", 1), "Add" => Arg("A", 0) + Arg("B", 0),
            "Subtract" => Vector3.Max(Arg("A", 0) - Arg("B", 0), Vector3.Zero), "Lerp" => Vector3.Lerp(Arg("A", 0), Arg("B", 1), Math.Clamp(Arg("T", .5f).X, 0, 1)),
            "OneMinus" => Vector3.Max(Vector3.One - Arg("X", 0), Vector3.Zero), "Saturate" => Vector3.Clamp(Arg("X", 0), Vector3.Zero, Vector3.One),
            "Combine" => new Vector3(Arg("R", 0).X, Arg("G", 0).X, Arg("B", 0).X),
            _ => new Vector3(.5f),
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
