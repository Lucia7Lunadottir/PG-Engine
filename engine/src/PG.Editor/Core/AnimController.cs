using System.Text.Json.Nodes;
using static PG.Editor.Core.Records;

namespace PG.Editor.Core;

/// <summary>
/// Контроллер анимаций .pgcontroller, как Animator Controller в Unity (перенос с editor core/anim/controller.py). Данные
/// неизменяемые: каждая функция возвращает новый контроллер — его можно отдать в doc.Edit, и Ctrl+Z вернёт прежний.
/// Группы состояний (Sub-State Machine) — <see cref="AnimGroups"/>.
/// </summary>
public static class AnimController
{
    public const string Suffix = ".pgcontroller", Any = "any";
    public static readonly string[] Types = ["Float", "Int", "Bool", "Trigger"];
    public static readonly IReadOnlyDictionary<string, string[]> Modes = new Dictionary<string, string[]>
        { ["Float"] = ["Greater", "Less"], ["Int"] = ["Greater", "Less", "Equals", "NotEqual"], ["Bool"] = ["If", "IfNot"], ["Trigger"] = ["If"] };
    public static readonly string[] Trees = ["Line", "Cartesian", "Directional"];

    public static JsonObject Layer(string name, double weight = 1.0) => new()
        { ["name"] = name, ["weight"] = weight, ["mask"] = null, ["default"] = "", ["states"] = new JsonObject(), ["groups"] = new JsonObject(), ["transitions"] = new JsonArray() };

    public static JsonObject Empty() => new() { ["parameters"] = new JsonArray(), ["layers"] = new JsonArray(Layer("Base Layer")) };

    public static JsonObject Motion(string clip = "", double threshold = 0, double speed = 1, double x = 0, double y = 0) =>
        new() { ["clip"] = clip, ["threshold"] = threshold, ["speed"] = speed, ["x"] = x, ["y"] = y };

    public static JsonObject State(string name, double x = 0, double y = 0, string clip = "") => new()
    {
        ["name"] = name, ["x"] = x, ["y"] = y, ["motions"] = new JsonArray(Motion(clip)), ["tree"] = Trees[0], ["blend"] = "", ["blendY"] = "", ["speed"] = 1.0,
        ["speedParameter"] = "", ["group"] = "", ["behaviours"] = new JsonArray(),
    };

    /// <summary>Новая стрелка. Из Any State и входа группы — без Exit Time (переход сразу по условию).</summary>
    public static JsonObject Transition(string start, string end)
    {
        bool instant = start == Any || start.StartsWith(AnimGroups.Entry);
        return new JsonObject
        {
            ["id"] = Document.NewId(), ["from"] = start, ["to"] = end, ["conditions"] = new JsonArray(), ["exitTime"] = instant ? null : .9,
            ["duration"] = .2, ["fixed"] = true, ["offset"] = 0.0, ["toSelf"] = false,
        };
    }

    private static double Float(JsonNode? n, double fallback = 0) =>
        n is null ? fallback : Section.Number(n) ?? (Text(n) is { } s ? double.Parse(s, System.Globalization.CultureInfo.InvariantCulture)
            : n is JsonValue b && b.TryGetValue<bool>(out var flag) ? (flag ? 1 : 0) : throw new FormatException("not a number"));

    private static string Str(JsonNode? n) => Text(n) ?? n?.ToJsonString() ?? "None";

    /// <summary>Прочитать .pgcontroller, дополнив недостающее. Испорчен — FormatException.</summary>
    public static JsonObject Load(string path)
    {
        var raw = JsonNode.Parse(File.ReadAllText(path))!.Map();
        JsonObject result;
        try
        {
            var parameters = new JsonArray([.. raw["parameters"]!.AsArray().Select(p => (JsonNode)Parameter(p!.Map()))]);
            var layers = new JsonArray([.. raw["layers"]!.AsArray().Select(l => (JsonNode)LayerOf(l!.Map()))]);
            result = new JsonObject { ["parameters"] = parameters, ["layers"] = layers };
        }
        catch (Exception e) when (e is InvalidOperationException or NullReferenceException or KeyNotFoundException or InvalidCastException or System.Text.Json.JsonException)
        {
            throw new FormatException($"bad controller: {e.Message}", e);
        }
        return result["layers"]!.AsArray().Count > 0 ? result : Empty();
    }

    /// <summary>Параметр из файла: имя строкой, неизвестный тип — Float, значение по умолчанию — числом.</summary>
    private static JsonObject Parameter(JsonObject raw)
    {
        var kind = Text(raw["type"]) is { } t && Types.Contains(t) ? t : "Float";
        if (!raw.ContainsKey("type")) throw new FormatException("parameter without type");
        return new JsonObject { ["name"] = Str(raw["name"] ?? throw new FormatException("parameter without name")), ["type"] = kind, ["default"] = Float(raw["default"]) };
    }

    /// <summary>Слой из файла: недостающие поля — по умолчанию; ссылки на пропавшие группы и стрелки к пропавшему — убрать.</summary>
    private static JsonObject LayerOf(JsonObject raw)
    {
        var states = new JsonObject();
        foreach (var (i, s) in raw["states"] as JsonObject ?? [])
        {
            var one = Merge(State(Str(s!["name"] ?? i)), s!.Map());
            one["motions"] = new JsonArray([.. one["motions"]!.AsArray().Select(m => (JsonNode)Merge(Motion(), m!.Map()))]);
            if (!(Text(one["tree"]) is { } tree && Trees.Contains(tree))) one["tree"] = Trees[0];
            states[i] = one;
        }
        var boxes = new JsonObject();
        foreach (var (i, g) in raw["groups"] as JsonObject ?? []) boxes[i] = Merge(AnimGroups.Group(Str(g!["name"] ?? i)), g!.Map());
        foreach (var (_, s) in states) if (!boxes.ContainsKey(Text(s!["group"]) ?? "\0")) s["group"] = "";
        foreach (var (_, g) in boxes) if (!boxes.ContainsKey(Text(g!["parent"]) ?? "\0")) g["parent"] = "";
        var one2 = Merge(Layer(Str(raw["name"] ?? "")), raw);
        one2["states"] = states;
        one2["groups"] = boxes;
        one2["transitions"] = new JsonArray();
        var links = new JsonArray();
        foreach (var t in raw["transitions"] as JsonArray ?? [])
            if (AnimGroups.Known(one2, t!.Map())) links.Add(Merge(Transition(Str(t!["from"]), Str(t!["to"])), t.Map()));
        one2["transitions"] = links;
        return AnimGroups.Clean(one2);
    }

    // --- слой ---------------------------------------------------------------------------------------
    public static JsonObject WithLayer(JsonObject controller, int number, JsonObject fresh) =>
        With(controller, ("layers", new JsonArray([.. controller["layers"]!.AsArray().Select((l, n) => n == number ? fresh.DeepClone() : l!.DeepClone())])));

    public static (JsonObject Layer, string Id) AddState(JsonObject one, JsonObject fresh)
    {
        var i = Document.NewId();
        return (AnimGroups.Clean(With(one, ("states", With(one["states"]!.Map(), (i, fresh))))), i);
    }

    public static JsonObject SetState(JsonObject one, string i, params (string Key, JsonNode? Value)[] values) =>
        With(one, ("states", With(one["states"]!.Map(), (i, With(one["states"]![i]!.Map(), values)))));

    public static JsonObject RemoveState(JsonObject one, string i)
    {
        var states = new JsonObject();
        foreach (var (k, v) in one["states"]!.Map()) if (k != i) states[k] = v!.DeepClone();
        return AnimGroups.Clean(With(one, ("states", states)));
    }

    public static (JsonObject Layer, string Id) Connect(JsonObject one, string start, string end)
    {
        var fresh = Transition(start, end);
        return (With(one, ("transitions", new JsonArray([.. one["transitions"]!.AsArray().Select(t => t!.DeepClone()), fresh]))), (string)fresh["id"]!);
    }

    public static JsonObject SetTransition(JsonObject one, string i, params (string Key, JsonNode? Value)[] values) =>
        With(one, ("transitions", new JsonArray([.. one["transitions"]!.AsArray().Select(t => Text(t!["id"]) == i ? With(t.Map(), values) : t.DeepClone())])));

    public static JsonObject RemoveTransition(JsonObject one, string i) =>
        With(one, ("transitions", new JsonArray([.. one["transitions"]!.AsArray().Where(t => Text(t!["id"]) != i).Select(t => t!.DeepClone())])));

    public static JsonObject? FindTransition(JsonObject one, string i) => one["transitions"]!.AsArray().FirstOrDefault(t => Text(t!["id"]) == i) as JsonObject;

    // --- параметры ----------------------------------------------------------------------------------
    public static string KindOf(JsonObject controller, string name) =>
        controller["parameters"]!.AsArray().Where(p => Text(p!["name"]) == name).Select(p => Text(p!["type"])).FirstOrDefault() ?? "Float";

    public static string FreeName(JsonObject controller, string name0)
    {
        var taken = controller["parameters"]!.AsArray().Select(p => Text(p!["name"])).ToHashSet();
        var name = name0;
        for (int n = 2; taken.Contains(name); n++) name = $"{name0} {n}";
        return name;
    }

    public static JsonObject AddParameter(JsonObject controller, string kind) =>
        With(controller, ("parameters", new JsonArray([.. controller["parameters"]!.AsArray().Select(p => p!.DeepClone()),
            new JsonObject { ["name"] = FreeName(controller, $"New {kind}"), ["type"] = kind, ["default"] = 0.0 }])));

    /// <summary>Переименовать параметр вместе со всеми условиями и полями состояний, где он встречается.</summary>
    public static JsonObject RenameParameter(JsonObject controller, string old, string fresh)
    {
        if (fresh.Length == 0 || fresh == old || controller["parameters"]!.AsArray().Any(p => Text(p!["name"]) == fresh)) return controller;
        JsonNode Swap(JsonNode? name) => Text(name) == old ? fresh : name!.DeepClone();
        var layers = new JsonArray();
        foreach (var l in controller["layers"]!.AsArray())
        {
            var one = l!.Map();
            var states = new JsonObject();
            foreach (var (i, s) in one["states"]!.Map())
                states[i] = With(s!.Map(), ("blend", Swap(s!["blend"])), ("blendY", Swap(s!["blendY"])), ("speedParameter", Swap(s!["speedParameter"])));
            var transitions = new JsonArray([.. one["transitions"]!.AsArray().Select(t => (JsonNode)With(t!.Map(),
                ("conditions", new JsonArray([.. t!["conditions"]!.AsArray().Select(c => (JsonNode)With(c!.Map(), ("parameter", Swap(c!["parameter"]))))]))))]);
            layers.Add(With(one, ("states", states), ("transitions", transitions)));
        }
        var parameters = new JsonArray([.. controller["parameters"]!.AsArray().Select(p => (JsonNode)With(p!.Map(), ("name", Swap(p!["name"]))))]);
        return new JsonObject { ["parameters"] = parameters, ["layers"] = layers };
    }

    /// <summary>Без параметра name; условия стрелок с ним тоже убираются.</summary>
    public static JsonObject RemoveParameter(JsonObject controller, string name)
    {
        var layers = new JsonArray([.. controller["layers"]!.AsArray().Select(l => (JsonNode)With(l!.Map(), ("transitions",
            new JsonArray([.. l!["transitions"]!.AsArray().Select(t => (JsonNode)With(t!.Map(), ("conditions",
                new JsonArray([.. t!["conditions"]!.AsArray().Where(c => Text(c!["parameter"]) != name).Select(c => c!.DeepClone())]))))])))) ]);
        var parameters = new JsonArray([.. controller["parameters"]!.AsArray().Where(p => Text(p!["name"]) != name).Select(p => p!.DeepClone())]);
        return new JsonObject { ["parameters"] = parameters, ["layers"] = layers };
    }

    /// <summary>Условие для новой стрелки: первый параметр и его первый режим. Параметров нет — null.</summary>
    public static JsonObject? NewCondition(JsonObject controller)
    {
        if (controller["parameters"]!.AsArray().FirstOrDefault() is not JsonObject first) return null;
        return new JsonObject { ["parameter"] = first["name"]!.DeepClone(), ["mode"] = Modes[(string)first["type"]!][0], ["value"] = 0.0 };
    }
}
