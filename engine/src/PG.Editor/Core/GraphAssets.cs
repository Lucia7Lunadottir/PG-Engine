using System.Text.Json.Nodes;

namespace PG.Editor.Core;

/// <summary>
/// Shader Graph (.pgshader) и VFX Graph (.pgvfx) на диске (перенос с editor core/assets/shader_files.py, vfx_files.py):
/// заготовка нового графа, чтение с обновлением старого формата, поля, которые граф отдаёт материалу или объекту.
/// Что редактор выучил о файлах (поля шейдеров, настройки поверхности, поля эффектов) — здесь же, по ключу файла.
/// </summary>
public sealed class GraphAssets(SchemaRules rules)
{
    public const string ShaderSuffix = ".pgshader", VfxSuffix = ".pgvfx";
    public const int ShaderFormat = 2, VfxFormat = 1;

    private static readonly Dictionary<string, (string Value, string Kind)> ShaderNamed = new() { ["Float"] = ("Value", "float"), ["Color"] = ("Color", "color"), ["Texture"] = ("File", "file") };
    private static readonly Dictionary<string, (string Value, string Kind)> VfxNamed = new() { ["Float"] = ("Value", "float"), ["Vector3"] = ("Value", "vec3"), ["Color"] = ("Color", "color") };
    private static readonly string[] Chain = ["Spawn", "Initialize", "Update", "OutputBillboard"];
    private const double Step = 260, Gap = 70;

    /// <summary>Поля шейдеров (файл → поля), настройки поверхности, поля эффектов.</summary>
    public Dictionary<string, JsonObject> Shaders { get; } = [];

    public Dictionary<string, JsonObject> Surfaces { get; } = [];

    public Dictionary<string, JsonObject> Effects { get; } = [];

    private JsonObject Defaults(string section, string type) => SchemaRules.DefaultsOf(rules.Node(section, type)?["fields"] as JsonObject ?? []);

    private JsonObject Node(string section, string type, double x, double y, params (string, JsonNode?)[] values) =>
        new() { ["type"] = type, ["x"] = x, ["y"] = y, ["values"] = Records.With(Defaults(section, type), values) };

    private static JsonObject Link(string a, string outPort, string b, string inPort) =>
        new() { ["type"] = "link", ["from"] = new JsonArray(a, outPort), ["to"] = new JsonArray(b, inPort) };

    // --- шейдер ------------------------------------------------------------------------------------------
    /// <summary>С чего начинается новый шейдер: цвет, подключённый к поверхности.</summary>
    public JsonObject ShaderStarter()
    {
        string surface = Document.NewId(), color = Document.NewId();
        return new JsonObject
        {
            [color] = Node("shader", "Color", -320.0, 0.0, ("Name", "Color")), [surface] = Node("shader", "Surface", 0.0, 0.0),
            [Document.NewId()] = Link(color, "RGB", surface, "Color"),
        };
    }

    public JsonObject LoadShader(string path)
    {
        var (version, nodes) = GraphFiles.Read(path, "shader", rules);
        return (Section.Number(version) ?? 1) >= ShaderFormat ? nodes : Upgraded(nodes);
    }

    public static void SaveShader(string path, JsonObject nodes) => GraphFiles.Write(path, nodes, ShaderFormat);

    private static string? SurfaceOf(JsonObject nodes) => nodes.Select(n => n.Key).Order(StringComparer.Ordinal).FirstOrDefault(i => Records.Text(nodes[i]!["type"]) == "Surface");

    /// <summary>До формата 2 сила свечения не действовала при проводе к Emission — таким ставим 1, чтобы не погасли.</summary>
    public static JsonObject Upgraded(JsonObject nodes)
    {
        if (SurfaceOf(nodes) is not { } found) return nodes;
        bool wired = nodes.Any(n => Records.Text(n.Value!["type"]) == "link" && n.Value["to"] is JsonArray to && Records.Text(to[0]) == found && Records.Text(to[1]) == "Emission");
        var values = nodes[found]!["values"] as JsonObject ?? [];
        if (!wired || Section.Number(values["EmissionPower"]) is not (null or 0)) return nodes;
        var result = Records.Merge(nodes);
        result[found] = Records.With(nodes[found]!.Map(), ("values", Records.With(values, ("EmissionPower", 1.0))));
        return result;
    }

    private JsonObject Exposed(JsonObject nodes, string section, Dictionary<string, (string Value, string Kind)> named, bool sorted)
    {
        var fields = new JsonObject();
        var ids = sorted ? nodes.Select(n => n.Key).Order(StringComparer.Ordinal) : nodes.Select(n => n.Key);
        foreach (var i in ids)
        {
            var v = nodes[i]!.Map();
            var type = Records.Text(v["type"]) ?? "";
            if (!named.TryGetValue(type, out var spec) || Records.Text(v["values"]?["Name"]) is not { Length: > 0 } name || fields.ContainsKey(name)) continue;
            var field = new JsonObject { ["kind"] = spec.Kind, ["default"] = v["values"]![spec.Value]?.DeepClone() };
            if (rules.Node(section, type)?["fields"]?[spec.Value]?["options"] is JsonArray options) field["options"] = options.DeepClone();
            fields[name] = field;
        }
        return fields;
    }

    /// <summary>Поля, которые граф отдаёт материалу: узлы с именем.</summary>
    public JsonObject ShaderFields(JsonObject nodes) => Exposed(nodes, "shader", ShaderNamed, false);

    /// <summary>Все настройки узла Surface: значения — из графа; куда подведён провод, поле заперто.</summary>
    public JsonObject Surface(JsonObject nodes)
    {
        if (SurfaceOf(nodes) is not { } found) return [];
        var wired = nodes.Where(n => Records.Text(n.Value!["type"]) == "link" && Records.Text(n.Value["to"]?[0]) == found).Select(n => Records.Text(n.Value!["to"]![1])).ToHashSet();
        var values = nodes[found]!["values"] as JsonObject ?? [];
        var result = new JsonObject();
        foreach (var (name, spec) in rules.Node("shader", "Surface")?["fields"] as JsonObject ?? [])
            result[name] = Records.With(spec!.Map(), ("default", values.ContainsKey(name) ? values[name]?.DeepClone() : spec!["default"]?.DeepClone()), ("locked", wired.Contains(name)));
        return result;
    }

    public void LearnShader(string key, JsonObject nodes)
    {
        Shaders[key] = ShaderFields(nodes);
        Surfaces[key] = Surface(nodes);
    }

    // --- эффект ------------------------------------------------------------------------------------------
    private double Height(string type)
    {
        var spec = rules.Node("vfx", type);
        int side = new[] { spec?["in"] as JsonObject, spec?["out"] as JsonObject }.SelectMany(p => p ?? []).Count(p => Records.Text(p.Value) != "particles");
        return 34 + 26 * Math.Max(1, side) + 10;
    }

    /// <summary>С чего начинается новый эффект: огонёк. Блоки — столбиком сверху вниз, значения — слева.</summary>
    public JsonObject VfxStarter()
    {
        var nodes = new JsonObject();
        string Put(string type, double x, double y, params (string, JsonNode?)[] values)
        {
            var id = Document.NewId();
            nodes[id] = Node("vfx", type, x, y, values);
            return id;
        }
        void Wire(string a, string o, string b, string i) => nodes[Document.NewId()] = Link(a, o, b, i);
        var chain = new List<string>();
        var tops = new List<double>();
        double y = 0;
        for (int n = 0; n < Chain.Length; n++)
        {
            chain.Add(Put(Chain[n], 0.0, y));
            tops.Add(y);
            if (n > 0) Wire(chain[n - 1], "Particles", chain[n], "Particles");
            y += Height(Chain[n]) + Gap;
        }
        double left = -Step - 40;
        var cone = Put("Cone", left, tops[1], ("Radius", .3));
        var speed = Put("RandomVelocity", left, tops[1] + Height("Cone") + 30);
        var whirl = Put("Turbulence", left, tops[2]);
        var colors = Put("Gradient", left, tops[3]);
        var shrink = Put("Curve", left, tops[3] + Height("Gradient") + 30, ("Points", new JsonArray(new JsonArray(0.0, .3), new JsonArray(1.0, .05))));
        Wire(cone, "Position", chain[1], "Position");
        Wire(speed, "Velocity", chain[1], "Velocity");
        Wire(whirl, "Force", chain[2], "Force");
        Wire(colors, "RGB", chain[3], "Color");
        Wire(colors, "Alpha", chain[3], "Alpha");
        Wire(shrink, "Value", chain[3], "Size");
        return nodes;
    }

    public JsonObject LoadVfx(string path) => GraphFiles.Read(path, "vfx", rules).Nodes;

    public static void SaveVfx(string path, JsonObject nodes) => GraphFiles.Write(path, nodes, VfxFormat);

    /// <summary>Поля, которые граф отдаёт объекту: узлы с именем.</summary>
    public JsonObject VfxFields(JsonObject nodes) => Exposed(nodes, "vfx", VfxNamed, true);

    public void LearnVfx(string key, JsonObject nodes) => Effects[key] = VfxFields(nodes);

    public void Forget()
    {
        Shaders.Clear();
        Surfaces.Clear();
        Effects.Clear();
    }
}
