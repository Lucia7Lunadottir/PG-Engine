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

    /// <summary>Шейдер кодом (.pgsl): его файл. Пусто — граф.</summary>
    public string File { get; init; } = "";

    /// <summary>Шейдер кодом: строка файла = CodeLines[вход] + строка собранного шейдера. Чтобы ошибку назвать по-человечески.</summary>
    public IReadOnlyDictionary<string, int> CodeLines { get; init; } = new Dictionary<string, int>();

    /// <summary>Ошибка сборщика шейдеров → «Lava.pgsl:7: …».</summary>
    public string Explain(string port, string error) => System.Text.RegularExpressions.Regex.Replace(error, @"\S*\.sdsl\((\d+),\d+\):\s*(?:SDSL\d+:\s*)?",
        m => $"{File}:{int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) + CodeLines.GetValueOrDefault(port)}: ");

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
internal sealed class GraphWriter(JsonElement json) : GraphCode(json)
{
    private static readonly Dictionary<string, int> Outputs = new()
    {
        ["Color"] = 3, ["Normal"] = 3, ["Metallic"] = 1, ["Roughness"] = 1, ["Emission"] = 3, ["Alpha"] = 1, [ShaderGraph.Offset] = 3,
    };

    private readonly List<GraphPicture> pictures = [];
    private readonly Dictionary<string, int> pictureSlots = [];
    private bool vertex, transparent;

    /// <summary>Можно ли смотреть, что нарисовано позади.</summary>
    private bool Screen => transparent && !vertex;

    protected override int MostValues => ShaderGraph.MostValues;

    protected override string ValueText(int i) => $"PgValues[{i}]";

    public ShaderGraph? Write()
    {
        var root = Nodes.Where(n => Kind(n.Value) == "Surface").Select(n => n.Key).Order(StringComparer.Ordinal).FirstOrDefault();
        if (root is null) return null;
        transparent = Fields(root).Text("Blend", "") == "Transparent";
        var sources = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (port, size) in Outputs)
        {
            // прозрачность едет вместе с цветом: по ней вырезаются дырки
            bool alpha = port is "Color" or "Emission" && Wires.ContainsKey((root, "Alpha"));
            if (!Wires.ContainsKey((root, port)) && !(alpha && port == "Color")) continue;
            Begin();
            vertex = port == ShaderGraph.Offset;
            var text = In(root, port, size, port == "Color" ? "float3(1, 1, 1)" : Fit("0", 1, size));
            if (port == "Roughness") text = $"(1.0f - saturate({text}))";
            var a = alpha ? In(root, "Alpha", 1, "1") : "1";
            // Stride сам переводит нормаль из 0…1 в −1…1
            if (vertex)
            {
                sources[port] = $"{Lines}        return {text};\n";
                continue;
            }
            var full = size == 1 ? $"float4({text}, 0, 0, 1)" : port == "Normal" ? $"float4({text} * 0.5f + 0.5f, 1)" : $"float4({text}, {a})";
            sources[port] = $"{Lines}        return {full};\n";
        }
        var all = string.Concat(sources.Select(s => s.Key + s.Value));
        var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(all)))[..16];
        return new ShaderGraph(id, sources, Values, pictures, Fields(root)) { Glow = now => Wires.TryGetValue((root, "Emission"), out var from) ? Guess(from.Node, now, 0) : Vector3.Zero };
    }

    // --- числа и картинки ---------------------------------------------------------------------------
    /// <summary>Номер картинки, подключённой к узлу; null — не подключена.</summary>
    private int? Picture(string node, bool linear)
    {
        if (!Wires.TryGetValue((node, "Texture"), out var from) || !Nodes.TryGetValue(from.Node, out var json) || Kind(json) != "Texture") return null;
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
    protected override (string Text, int Size) Node(string n, string port)
    {
        if (Maths(n, port) is { } known) return known;
        return Kind(Nodes[n]) switch
        {
            "Time" => ("PgClock.x", 1),
            "UV" => ("streams.TexCoord", 2),
            "WorldPosition" => ("streams.PositionWS.xyz", 3),
            "WorldNormal" => (vertex ? "PgVertexNormal()" : "streams.normalWS", 3),
            "ViewDirection" => ("normalize(Eye.xyz - streams.PositionWS.xyz)", 3),
            "SampleTexture" => port == "Alpha" ? (Sample(n, false) + ".a", 1) : (Sample(n, false) + ".rgb", 3),
            "SampleNormal" => ($"PgBump({Sample(n, true)}, {In(n, "Strength", 1, "1")})", 3),
            "Tiling" => ($"({Uv(n)} * float2({In(n, "X", 1, "1")}, {In(n, "Y", 1, "1")}) + float2({In(n, "ScrollX", 1, "0")}, {In(n, "ScrollY", 1, "0")}) * PgClock.x)", 2),
            "Parallax" => (vertex || Picture(n, true) is not { } heights ? Uv(n) : $"PgParallax(PgPicture{heights}, {Uv(n)}, {In(n, "Depth", 1, "0.1f")}, {In(n, "Steps", 1, "24")})", 2),
            "Refraction" => (vertex ? Uv(n) : $"PgInside({Uv(n)}, {In(n, "Depth", 1, "0.05f")}, {In(n, "IOR", 1, "1.33f")})", 2),
            "InstanceData" => port switch
            {
                "RGB" => (vertex ? "float3(0, 0, 0)" : "streams.PgData.xyz", 3),
                _ => (vertex ? "0" : $"streams.PgData.{port.ToLowerInvariant()}", 1),
            },
            // доли четырёх слоёв краски земли (с правилами и сплайнами); у обычных моделей — первый слой
            "TerrainLayers" => (vertex ? "0" : $"PgLayers({LayerOf(port) / 4}).{"xyzw"[LayerOf(port) % 4]}", 1),
            "SceneColor" => (Screen ? $"PgBehind({In(n, "Shift", 2, "float2(0, 0)")})" : "float3(0, 0, 0)", 3),
            "SceneDepth" => (Screen ? "PgThickness()" : "0", 1),
            "Noise" => ($"PgFractal({Uv(n)} * {In(n, "Scale", 1, "10")}, {In(n, "Detail", 1, "1")}, {In(n, "Roughness", 1, "0.5f")}, {In(n, "Contrast", 1, "1")})", 1),
            "Voronoi" => ($"PgVoronoi({Uv(n)} * {In(n, "Scale", 1, "5")}, {In(n, "Randomness", 1, "1")})", 1),
            "Checker" => ($"PgChecker({Uv(n)} * {In(n, "Scale", 1, "4")})", 1),
            "Fresnel" => (vertex ? "0" : $"PgFresnel({In(n, "Power", 1, "3")})", 1),
            _ => ("0", 1),
        };
    }

    /// <summary>Номер слоя с нуля из имени выхода Layer1…Layer8.</summary>
    private static int LayerOf(string port) => int.TryParse(port.AsSpan(Math.Min(5, port.Length)), out int n) ? Math.Clamp(n - 1, 0, 7) : 0;

    /// <summary>Цвет узла на глаз: числа и цвета считаем честно, узоры и картинки принимаем за серые.</summary>
    private Vector3 Guess(string n, Vector3[] now, int deep)
    {
        if (deep > 16 || !Nodes.TryGetValue(n, out var json)) return Vector3.Zero;
        Vector3 Slot(string field, float usual) => SlotOf(n, field) is var i and >= 0 && i < now.Length ? now[i] : new Vector3(Fields(n).Float(field, usual));
        Vector3 Arg(string port, float usual) => Wires.TryGetValue((n, port), out var from) ? Guess(from.Node, now, deep + 1) : Slot(port, usual);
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
}
