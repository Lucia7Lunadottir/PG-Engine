using System.Text.Json.Nodes;

namespace PG.Editor.Core;

/// <summary>
/// Правила содержимого по описаниям, которые пишет сборка движка (data/generated: components.json, shader_nodes.json,
/// vfx_nodes.json, logic_constructs.json, builtin_nodes.json, assets.json) — то же, чем чинит файл Python (schema.fill).
/// Провода «Логики» проверяются не здесь: их кружки зависят от других узлов и файлов (её типы, интерфейсы) — такой
/// провод остаётся, как и в Python для «свободных» узлов.
/// </summary>
public sealed class SchemaRules : IRecordRules
{
    private static readonly string[] Stateless = ["header", "button"];

    /// <summary>Вид поля и значение по умолчанию у входа узла «Логики» (editor builtin_nodes.FIELD).</summary>
    private static readonly Dictionary<string, (string Kind, JsonNode? Default)> LogicField = new()
    {
        ["float"] = ("float", 0), ["int"] = ("int", 0), ["bool"] = ("bool", false), ["Text"] = ("str", ""),
        ["Vector3"] = ("vec3", new JsonArray(0, 0, 0)), ["Color"] = ("color", "#ffffff"),
    };

    private readonly Dictionary<string, JsonObject> components, builtIn;
    private readonly JsonObject assets;
    private readonly JsonObject needs;
    private readonly Dictionary<string, JsonObject> data = [];
    private readonly Dictionary<string, Dictionary<string, string>> calls = [];

    /// <summary>Что умеют вызывать события: компонент → {метод: что ему нужно}. Object — у любого объекта (schema.BUILT_IN_CALLS).</summary>
    public static readonly IReadOnlyDictionary<string, Dictionary<string, string>> BuiltInCalls = new Dictionary<string, Dictionary<string, string>>
    {
        ["Object"] = new() { ["Destroy"] = "", ["LoadScene"] = "asset:Scene", ["SetLanguage"] = "str", ["PlayVideo"] = "asset:Video", ["Quit"] = "" },
        ["Animator"] = new() { ["SetTrigger"] = "str", ["Play"] = "int" }, ["NavAgent"] = new() { ["ResetPath"] = "" },
        ["ParticleSystem"] = new() { ["Play"] = "", ["Stop"] = "", ["Emit"] = "int" },
        ["AudioSource"] = new() { ["Play"] = "", ["Stop"] = "", ["Pause"] = "", ["UnPause"] = "", ["PlayClip"] = "asset:AudioClip" },
    };

    /// <summary>Встроенные вызовы и вызовы методов скриптов проекта (calls:Имя).</summary>
    public IEnumerable<KeyValuePair<string, Dictionary<string, string>>> Calls => BuiltInCalls.Concat(calls.Where(c => !BuiltInCalls.ContainsKey(c.Key)))
        .Select(c => calls.TryGetValue(c.Key, out var own) ? KeyValuePair.Create(c.Key, own) : c);

    /// <summary>Имена видов ассетов для списка типов «Логики»: Timeline, Scene…</summary>
    /// <summary>Поля настроек импорта ассета (asset:Texture → поля паспорта); нет настроек — пусто.</summary>
    public JsonObject ImportFields(string kind) => assets[kind]?["settings"] as JsonObject ?? [];

    public IEnumerable<string> AssetNames => assets.Select(a => a.Key["asset:".Length..]);

    /// <summary>Описание полей компонента (как в components.json); неизвестный — null.</summary>
    public JsonObject? ComponentSpec(string name) => components.GetValueOrDefault(name);

    /// <summary>Поля компонента со значением (без заголовков и кнопок); неизвестный — пусто.</summary>
    public IEnumerable<string> ComponentFields(string name) =>
        components.TryGetValue(name, out var fields) ? fields.Where(f => !Stateless.Contains((string?)f.Value!["kind"] ?? "")).Select(f => f.Key) : [];
    private readonly Dictionary<string, JsonObject> settings = [];

    /// <summary>Размеры готовых форм (PG.Rendering/Primitives.cs): имя → размер коробки.</summary>
    public Dictionary<string, (float X, float Y, float Z)> Meshes { get; } = [];

    /// <summary>Поля материала .pgmat (страница material в settings.json).</summary>
    public JsonObject MaterialFields { get; private set; } = [];

    /// <summary>Поля настроек импорта модели (страница model в settings.json).</summary>
    public JsonObject ModelFields { get; private set; } = [];

    /// <summary>Страницы настроек проекта (struct с [SettingsPage("project/…")]): страница → поля, по порядку.</summary>
    public IReadOnlyDictionary<string, JsonObject> SettingsPages => settings;
    private readonly Dictionary<string, Dictionary<string, JsonObject>> nodes = [];

    public SchemaRules(string generated)
    {
        JsonObject Load(string name) => (JsonObject)JsonNode.Parse(File.ReadAllText(System.IO.Path.Combine(generated, name)))!;
        builtIn = Load("components.json").ToDictionary(c => c.Key, c => (JsonObject)c.Value!);
        components = new Dictionary<string, JsonObject>(builtIn);
        nodes["shader"] = Load("shader_nodes.json").ToDictionary(c => c.Key, c => (JsonObject)c.Value!);
        nodes["vfx"] = Load("vfx_nodes.json").ToDictionary(c => c.Key, c => (JsonObject)c.Value!);
        assets = Load("assets.json");
        foreach (var (page, fields) in Load("settings.json"))
            if (page.StartsWith("project/")) settings[page["project/".Length..]] = (JsonObject)fields!;
            else if (page == "model") ModelFields = (JsonObject)fields!;
            else if (page == "material") MaterialFields = (JsonObject)fields!;
        needs = Load("component_needs.json");
        foreach (var (name, size) in Load("meshes.json"))
            Meshes[name] = ((float)Section.Number(size![0])!, (float)Section.Number(size[1])!, (float)Section.Number(size[2])!);
        var logic = Load("logic_constructs.json").ToDictionary(c => c.Key, c => (JsonObject)c.Value!);
        var builtin = System.IO.Path.Combine(generated, "builtin_nodes.json");
        if (File.Exists(builtin))
            foreach (var (name, about) in Load("builtin_nodes.json")) logic[name] = Builtin((JsonObject)about!, assets);
        nodes["logic"] = logic;
    }

    /// <summary>Тип «Логики» → кружок: массивы — array, ассет — свой (asset:Timeline), остальное по таблице (builtin_nodes.port).</summary>
    private static string Port(string kind, JsonObject assets) =>
        kind.EndsWith("[]") ? "array" : assets.ContainsKey(kind) ? kind
            : kind switch { "float" or "int" => "float", "bool" => "bool", "Text" => "string", "Vector3" => "vector3", "Color" => "color", "Object" => "object", _ => "any" };

    /// <summary>Узел из метода C# [LogicNode]: поля — входы с видом поля, кружки — параметры и результат (editor builtin_nodes.spec_of).</summary>
    private static JsonObject Builtin(JsonObject about, JsonObject assets)
    {
        var ins = new JsonObject();
        foreach (var p in about["params"]!.AsArray().OfType<JsonObject>()) ins[(string)p["name"]!] = Port((string)p["kind"]!, assets);
        var returns = (string?)about["returns"] ?? "none";
        JsonObject inputs, outputs;
        if (returns == "none")
        {
            inputs = Records.Merge(new JsonObject { ["Do"] = "flow" }, ins);
            outputs = new JsonObject { ["Then"] = "flow" };
        }
        else
        {
            inputs = ins;
            outputs = new JsonObject { [(string?)about["out"] ?? "Result"] = Port(returns, assets) };
        }
        var fields = new JsonObject();
        foreach (var p in about["params"]!.AsArray().OfType<JsonObject>())
        {
            var (name, kind) = ((string)p["name"]!, (string?)p["field"] ?? "");
            if (assets.ContainsKey(kind)) fields[name] = new JsonObject { ["kind"] = "file", ["default"] = "" };
            else if (p["options"] is JsonArray options) fields[name] = new JsonObject { ["kind"] = "enum", ["default"] = p["default"]?.DeepClone() ?? options[0]?.DeepClone() };
            else if (LogicField.TryGetValue(kind, out var f)) fields[name] = new JsonObject { ["kind"] = f.Kind, ["default"] = p.ContainsKey("default") ? p["default"]?.DeepClone() : f.Default?.DeepClone() };
        }
        return new JsonObject { ["fields"] = fields, ["builtin"] = true, ["in"] = inputs, ["out"] = outputs };
    }

    /// <summary>
    /// Компоненты из C#-кода её проекта (editor schema.set_project_components): прежние забываются, встроенные главнее.
    /// Поле-ассет (вид из assets.json) — выбор файла: kind file, по умолчанию "".
    /// </summary>
    public void UseProject(JsonObject project)
    {
        foreach (var name in components.Keys.Where(n => !builtIn.ContainsKey(n)).ToList()) components.Remove(name);
        data.Clear();
        calls.Clear();
        foreach (var (name, node) in project)
        {
            if (node is JsonObject methods && name.StartsWith("calls:"))
            {
                calls[name["calls:".Length..]] = methods.ToDictionary(m => m.Key, m => Records.Text(m.Value) ?? m.Value?.ToJsonString() ?? "");
                continue;
            }
            if (node is JsonObject own0 && name.StartsWith("data:"))
            {
                data[name["data:".Length..]] = (JsonObject)own0.DeepClone();         // класс данных .pgdata (ScriptableObject)
                continue;
            }
            if (builtIn.ContainsKey(name) || node is not JsonObject fields) continue;
            var own = new JsonObject();
            foreach (var (field, spec) in fields)
            {
                var copy = (JsonObject)spec!.DeepClone();
                if ((string?)copy["kind"] is { } kind && assets.ContainsKey(kind))
                {
                    copy["kind"] = "file";
                    copy["default"] = "";
                }
                own[field] = copy;
            }
            components[name] = own;
        }
    }

    public void Migrate(JsonObject item) => Migrations.SplitHero(item);

    private readonly HashSet<string> projectNodes = [];

    /// <summary>Добавить узел «Логики» из кода проекта (или пустышку пропавшего): его заменит следующая сборка.</summary>
    public void AddLogicNode(string name, JsonObject spec)
    {
        projectNodes.Add(name);
        nodes["logic"][name] = spec;
    }

    /// <summary>Забыть узлы из кода проекта и пустышки: пришла новая сборка.</summary>
    public void ForgetProjectNodes()
    {
        foreach (var name in projectNodes) nodes["logic"].Remove(name);
        projectNodes.Clear();
    }

    /// <summary>Описания узлов «Логики» (конструкции и методы [LogicNode]).</summary>
    public IReadOnlyDictionary<string, JsonObject> LogicSpecs => nodes["logic"];

    /// <summary>Описание узла графа (in, out, fields); неизвестный — null.</summary>
    public JsonObject? Node(string section, string type) => nodes.TryGetValue(section, out var all) && all.TryGetValue(type, out var spec) ? spec : null;

    /// <summary>Вид ассета «asset:Timeline» по короткому имени Timeline (как у Python ports.PORT); не ассет — null.</summary>
    public string? AssetKind(string kind) => assets.ContainsKey("asset:" + kind) ? "asset:" + kind : null;

    /// <summary>Имена компонентов (встроенных и из кода проекта).</summary>
    public IEnumerable<string> ComponentNames => components.Keys;

    /// <summary>Поля класса данных .pgdata; неизвестный класс — без полей.</summary>
    public JsonObject DataFields(string type) => data.TryGetValue(type, out var fields) ? fields : [];

    /// <summary>Значения по умолчанию по полям (без заголовков и кнопок).</summary>
    public static JsonObject DefaultsOf(JsonObject fields)
    {
        var result = new JsonObject();
        foreach (var (field, node) in fields)
            if (!Stateless.Contains((string?)node!["kind"] ?? "")) result[field] = node["default"]?.DeepClone();
        return result;
    }

    /// <summary>Есть ли такой компонент (встроенный или из кода проекта).</summary>
    public bool Knows(string name) => components.ContainsKey(name);

    /// <summary>Что добавляется вместе с компонентом: [RequireComponent] (component_needs.json).</summary>
    public IReadOnlyList<string> Needs(string name) => needs[name] is JsonArray list ? [.. list.Select(n => (string)n!)] : [];

    /// <summary>Значения по умолчанию: так выглядит только что добавленный компонент (без скрытых — для «Сбросить»).</summary>
    public JsonObject Defaults(string name, bool withHidden = true)
    {
        var result = new JsonObject();
        foreach (var (field, node) in components[name])
        {
            var kind = (string?)node!["kind"] ?? "";
            if (Stateless.Contains(kind) || !withHidden && kind == "hidden") continue;
            result[field] = node["default"]?.DeepClone();
        }
        return result;
    }

    /// <summary>Значения компонента, заполненные по его полям (field_rules.fill).</summary>
    public JsonObject FillComponent(string name, JsonNode? values) => Fill(values, components[name]);

    /// <summary>Поля, которые видно в «Свойствах» (не hidden).</summary>
    public IEnumerable<string> Shown(string name) => components[name].Where(f => (string?)f.Value!["kind"] != "hidden").Select(f => f.Key);

    public JsonNode? Component(string name, JsonNode? values) =>
        components.TryGetValue(name, out var fields) ? Fill(Migrations.Upgrade(name, values), fields) : null;

    public string NodeType(string type) => Migrations.RenamedNodes.GetValueOrDefault(type, type);

    /// <summary>Неизвестный узел шейдера или VFX — файл испорчен (как в Python); в «Логике» — пустышка (метод удалили, проект не собран).</summary>
    public JsonObject? NodeValues(string section, string type, JsonNode? values)
    {
        if (!nodes.TryGetValue(section, out var all)) return null;
        if (all.TryGetValue(type, out var spec)) return Fill(values, spec["fields"] as JsonObject ?? []);
        if (section != "logic") throw new FormatException($"unknown {section} node: {type}");
        return Fill(values, []);
    }

    public void UnknownNode(string section, string type, IEnumerable<string> inputs, IEnumerable<string> outputs)
    {
        if (section == "logic" && Node(section, type) is null) LogicProjectNodes.Stale(this, type, inputs, outputs);
    }

    public bool LinkFits(string section, JsonObject items, JsonObject link)
    {
        if (section == "logic" || !nodes.TryGetValue(section, out var all)) return true;
        var (from, to) = ((JsonArray)link["from"]!, (JsonArray)link["to"]!);
        bool Has(JsonArray end, string side) =>
            items[(string)end[0]!] is JsonObject node && all.TryGetValue((string?)node["type"] ?? "", out var spec) && spec[side] is JsonObject ports && ports.ContainsKey((string)end[1]!);
        return Has(from, "out") && Has(to, "in");
    }

    /// <summary>Недостающие и неправильные значения — на значения по умолчанию (editor field_rules.fill). Порядок: что было, потом новое.</summary>
    public static JsonObject Fill(JsonNode? values, JsonObject fields)
    {
        var result = values is JsonObject o ? (JsonObject)o.DeepClone() : new JsonObject();
        foreach (var (name, node) in fields)
        {
            var field = (JsonObject)node!;
            var kind = (string?)field["kind"] ?? "";
            if (Stateless.Contains(kind) || Valid(result[name], kind, field["default"])) continue;
            result[name] = field["default"]?.DeepClone();
        }
        return result;
    }

    /// <summary>Тип значения, как его видит Python после json.loads: int и float различаются по записи числа.</summary>
    private static string PyType(JsonNode? node) => node switch
    {
        null => "none",
        JsonObject => "dict",
        JsonArray => "list",
        JsonValue v => v.GetValueKind() switch
        {
            System.Text.Json.JsonValueKind.String => "str",
            System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False => "bool",
            System.Text.Json.JsonValueKind.Number => v.ToJsonString().IndexOfAny(['.', 'e', 'E']) >= 0 || IsFloat(v) ? "float" : "int",
            _ => "none",
        },
        _ => "none",
    };

    private static bool IsFloat(JsonValue v) => v.TryGetValue<double>(out _) && !v.TryGetValue<long>(out _) && !v.TryGetValue<int>(out _);

    /// <summary>Подходит ли значение к полю (editor field_rules.valid). Нет значения — как null (у поля с null по умолчанию — подходит).</summary>
    private static bool Valid(JsonNode? value, string kind, JsonNode? fallback)
    {
        string type = PyType(value);
        bool number = type is "int" or "float";
        if (kind is "vec2" or "vec3")
            return value is JsonArray a && a.Count == kind[^1] - '0' && a.All(n => PyType(n) is "int" or "float");
        if (kind == "list") return type == "list";
        if (kind == "float") return number;
        return type == PyType(fallback);
    }
}
