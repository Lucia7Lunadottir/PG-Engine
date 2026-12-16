using System.Text.Json.Nodes;

namespace PG.Editor.Core;

/// <summary>
/// Назначения действия, как их видно во вкладке «Управление» (перенос с editor core/input/input_bindings.py): обычное,
/// ось из двух кнопок, четыре кнопки (2D), с одним или двумя модификаторами. В файле — те же записи, что читает движок
/// (PG.Game/Inputs/InputBinding.cs).
/// </summary>
public static class InputBindings
{
    public const string Plain = "plain", Axis = "axis", Vector = "vector", Mod1 = "mod1", Mod2 = "mod2";
    public static readonly string[] Composites = [Vector, Axis, Mod1, Mod2];
    public static readonly string[] Sides = ["up", "down", "left", "right"];

    private static JsonObject O(string json) => (JsonObject)JsonNode.Parse(json)!;

    /// <summary>Что добавить: вид → пустое назначение.</summary>
    public static JsonObject New(string kind) => kind switch
    {
        Plain => O("""{"kind": "control", "path": ""}"""),
        Axis => O("""{"kind": "keys", "left": "", "right": ""}"""),
        Vector => O("""{"kind": "keys", "up": "", "down": "", "left": "", "right": ""}"""),
        Mod1 => O("""{"kind": "control", "path": "", "with": "", "composite": "mod1"}"""),
        _ => O("""{"kind": "control", "path": "", "with": "", "with2": "", "composite": "mod2"}"""),
    };

    /// <summary>Какие составные подходят к типу действия.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> ForType = new Dictionary<string, string[]>
    {
        ["Button"] = [Plain, Mod1, Mod2], ["Axis"] = [Plain, Axis, Mod1, Mod2], ["Vector2"] = [Plain, Vector, Mod1, Mod2],
        ["Vector3"] = [Plain, Mod1, Mod2], ["Quaternion"] = [Plain, Mod1, Mod2], ["Integer"] = [Plain, Axis, Mod1, Mod2],
    };

    public static readonly IReadOnlyDictionary<string, string> Devices = new Dictionary<string, string>
        { ["Key"] = "keyboard", ["Mouse"] = "mouse", ["Pad"] = "gamepad", ["Joy"] = "joystick", ["Touch"] = "touch" };

    /// <summary>Processors, как в Input System: имя → параметры по умолчанию.</summary>
    public static readonly JsonObject Processors = O("""
        {"Clamp": {"min": 0.0, "max": 1.0}, "Invert": {}, "InvertVector2": {"invertX": true, "invertY": true},
         "Normalize": {"min": 0.0, "max": 1.0, "zero": 0.0}, "NormalizeVector2": {}, "Scale": {"factor": 1.0},
         "ScaleVector2": {"x": 1.0, "y": 1.0}, "AxisDeadzone": {"min": 0.0, "max": 0.0}, "StickDeadzone": {"min": 0.0, "max": 0.0},
         "InvertVector3": {"invertX": true, "invertY": true, "invertZ": true}, "NormalizeVector3": {}, "ScaleVector3": {"x": 1.0, "y": 1.0, "z": 1.0}}
        """);

    public static readonly IReadOnlyDictionary<string, string[]> ForValue = new Dictionary<string, string[]>
    {
        ["Axis"] = ["Clamp", "Invert", "Normalize", "Scale", "AxisDeadzone"], ["Button"] = ["Clamp", "Invert", "Normalize", "Scale", "AxisDeadzone"],
        ["Vector2"] = ["InvertVector2", "NormalizeVector2", "ScaleVector2", "StickDeadzone"], ["Vector3"] = ["InvertVector3", "NormalizeVector3", "ScaleVector3"],
        ["Quaternion"] = [], ["Integer"] = [],
    };

    /// <summary>Interactions с параметрами; 0 — из «Настроек проекта».</summary>
    public static readonly JsonObject Interactions = O("""
        {"Hold": {"duration": 0.0, "pressPoint": 0.0}, "MultiTap": {"tapTime": 0.0, "tapDelay": 0.0, "tapCount": 2, "pressPoint": 0.0},
         "Press": {"behavior": "PressOnly", "pressPoint": 0.0}, "SlowTap": {"duration": 0.0, "pressPoint": 0.0}, "Tap": {"duration": 0.0, "pressPoint": 0.0}}
        """);

    public static readonly IReadOnlyDictionary<string, string[]> Choices = new Dictionary<string, string[]>
    {
        ["behavior"] = ["PressOnly", "ReleaseOnly", "PressAndRelease"], ["mode"] = ["DigitalNormalized", "Digital", "Analog"], ["whichSideWins"] = ["Neither", "Positive", "Negative"],
    };

    public static readonly JsonObject CompositeParams = O("""{"vector": {"mode": "DigitalNormalized"}, "axis": {"minValue": -1.0, "maxValue": 1.0, "whichSideWins": "Neither"}}""");

    public static readonly string[] VectorPaths = ["Pad/LeftStick", "Pad/RightStick", "Pad/DPad", "Mouse/Delta", "Mouse/Position", "Pad/Touchpad", "Pad/Touchpad2",
        "Pad/Gyro", "Pad/Tilt", "Touch/Position", "Touch/Delta", "Joy/Hat"];

    private static string? Text(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private static bool Truthy(JsonNode? n) => n switch
    {
        null => false,
        JsonValue v when v.TryGetValue<bool>(out var b) => b,
        JsonValue v when v.TryGetValue<string>(out var s) => s.Length > 0,
        JsonArray a => a.Count > 0,
        JsonObject o => o.Count > 0,
        _ => Section.Number(n) is not (null or 0),
    };

    public static string KindOf(JsonObject binding)
    {
        if (Text(binding["kind"]) == "keys") return binding.ContainsKey("up") || binding.ContainsKey("down") ? Vector : Axis;
        if (Text(binding["composite"]) == Mod2 || binding.ContainsKey("with2")) return Mod2;
        return Text(binding["composite"]) == Mod1 || Truthy(binding["with"]) ? Mod1 : Plain;
    }

    /// <summary>Части составного назначения по порядку: [(ключ, путь)]; у обычного — одна часть «path».</summary>
    public static List<(string Key, string Path)> Parts(JsonObject binding)
    {
        var kind = KindOf(binding);
        string[] keys = kind switch
        {
            Vector => Sides,
            Axis => ["left", "right"],
            Mod1 => ["with", "path"],
            Mod2 => ["with", "with2", "path"],
            _ => ["path"],
        };
        return [.. keys.Select(k => (k, Text(binding[k]) ?? ""))];
    }

    /// <summary>Ключ перевода части: «Up», «Negative», «Modifier», «Binding».</summary>
    public static string PartTitle(string kind, string key) =>
        kind == Axis ? key == "left" ? "input.part_negative" : "input.part_positive" : $"input.part_{key}";

    /// <summary>Ключ перевода устройства по пути: Key/W → клавиатура.</summary>
    public static string Device(string path) => path.Length == 0 ? "" : $"input.device_{Devices.GetValueOrDefault(path.Split('/')[0], "other")}";

    /// <summary>Сменить вид составного назначения, сохранив, что можно: пути, обработчики.</summary>
    public static JsonObject Convert(JsonObject binding, string kind)
    {
        var old = Parts(binding).ToDictionary(p => p.Key, p => p.Path);
        var fresh = New(kind);
        foreach (var key in fresh.Select(e => e.Key).ToList())
            if (key is not ("kind" or "composite") && old.TryGetValue(key, out var path) && path.Length > 0) fresh[key] = path;
        if (kind is Mod1 or Mod2 or Plain && (Text(fresh["path"]) ?? "").Length == 0)
            fresh["path"] = Parts(binding).Select(p => p.Path).FirstOrDefault(p => p.Length > 0) ?? "";
        if (binding["processors"] is { } processors) fresh["processors"] = processors.DeepClone();
        return fresh;
    }

    public static JsonObject SetPart(JsonObject binding, string key, string path)
    {
        var result = (JsonObject)binding.DeepClone();
        result[key] = path;
        return result;
    }

    // --- списки Processors и Interactions: [{"name": …, параметры}] по порядку ---------------------------
    public static JsonArray Added(JsonArray items, string name, JsonObject table)
    {
        var item = new JsonObject { ["name"] = name };
        foreach (var (k, v) in (JsonObject)table[name]!) item[k] = v?.DeepClone();
        return [.. items.Select(i => i?.DeepClone()), item];
    }

    /// <summary>Сдвинуть пункт вверх (−1) или вниз (+1).</summary>
    public static JsonArray Moved(JsonArray items, int index, int step)
    {
        var result = new JsonArray([.. items.Select(i => i?.DeepClone())]);
        int other = index + step;
        if (other < 0 || other >= items.Count) return result;
        var (a, b) = (result[index]!.DeepClone(), result[other]!.DeepClone());
        result[index] = b;
        result[other] = a;
        return result;
    }

    public static JsonArray Changed(JsonArray items, int index, string key, JsonNode? value) =>
        [.. items.Select((item, n) =>
        {
            var copy = item!.DeepClone();
            if (n == index) copy[key] = value?.DeepClone();
            return copy;
        })];

    public static JsonArray Removed(JsonArray items, int index) => [.. items.Where((_, n) => n != index).Select(i => i?.DeepClone())];

    private static double Num(JsonNode? n, double fallback) => n is null ? fallback : Section.Number(n) ?? double.Parse((string)n!, System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Старые ключи обработки (scale, invertX, clampMin, normalize, deadzone) — в список processors, как их читает движок.</summary>
    public static JsonObject UpgradedBinding(JsonObject binding)
    {
        string[] oldKeys = ["scale", "invertX", "invertY", "clampMin", "clampMax", "normalize", "deadzone"];
        var old = oldKeys.Where(binding.ContainsKey).ToDictionary(k => k, k => binding[k]);
        if (old.Count == 0) return binding;
        bool vector = Text(binding["kind"]) == "keys" && (binding.ContainsKey("up") || binding.ContainsKey("down")) || VectorPaths.Contains(Text(binding["path"]) ?? "");
        var steps = new JsonArray();
        if (old.TryGetValue("deadzone", out var dead))
            steps.Add(new JsonObject { ["name"] = vector ? "StickDeadzone" : "AxisDeadzone", ["min"] = Num(dead, 0), ["max"] = 1.0 });
        double scale = Num(old.GetValueOrDefault("scale"), 1);
        if (scale != 1)
            steps.Add(vector ? new JsonObject { ["name"] = "ScaleVector2", ["x"] = scale, ["y"] = scale } : new JsonObject { ["name"] = "Scale", ["factor"] = scale });
        if (Truthy(old.GetValueOrDefault("invertX")) || Truthy(old.GetValueOrDefault("invertY")))
            steps.Add(vector ? new JsonObject { ["name"] = "InvertVector2", ["invertX"] = Truthy(old.GetValueOrDefault("invertX")), ["invertY"] = Truthy(old.GetValueOrDefault("invertY")) }
                : new JsonObject { ["name"] = "Invert" });
        if (old.ContainsKey("clampMin") || old.ContainsKey("clampMax"))
            steps.Add(new JsonObject { ["name"] = "Clamp", ["min"] = Num(old.GetValueOrDefault("clampMin"), -1), ["max"] = Num(old.GetValueOrDefault("clampMax"), 1) });
        if (Truthy(old.GetValueOrDefault("normalize")))
        {
            var step = new JsonObject { ["name"] = vector ? "NormalizeVector2" : "Normalize" };
            if (!vector) foreach (var (k, v) in (JsonObject)Processors["Normalize"]!) step[k] = v?.DeepClone();
            steps.Add(step);
        }
        var rest = new JsonObject();
        foreach (var (k, v) in binding)
            if (!old.ContainsKey(k)) rest[k] = v?.DeepClone();
        var processors = rest["processors"] is JsonArray had ? new JsonArray([.. had.Select(p => p?.DeepClone())]) : new JsonArray();
        foreach (var s in steps) processors.Add(s!.DeepClone());
        rest["processors"] = processors;
        return rest;
    }

    /// <summary>Старый жест (interaction, time, count) — в список interactions; назначения — с новым списком обработки.</summary>
    public static JsonObject UpgradedAction(JsonObject action)
    {
        var result = (JsonObject)action.DeepClone();
        result["bindings"] = new JsonArray([.. (action["bindings"] as JsonArray ?? []).Select(b => (JsonNode)UpgradedBinding((JsonObject)b!).DeepClone())]);
        var name = Text(result["interaction"]);
        var time = result["time"];
        var count = result["count"];
        foreach (var k in new[] { "interaction", "time", "count" }) result.Remove(k);
        if (name is not null && Interactions.ContainsKey(name))
        {
            var item = new JsonObject { ["name"] = name };
            foreach (var (k, v) in (JsonObject)Interactions[name]!) item[k] = v?.DeepClone();
            if (time is not null) item[name == "MultiTap" ? "tapDelay" : "duration"] = Num(time, 0);
            if (count is not null && name == "MultiTap") item["tapCount"] = (long)Num(count, 2);
            result["interactions"] = new JsonArray([item, .. (result["interactions"] as JsonArray ?? []).Select(i => i?.DeepClone())]);
        }
        return result;
    }

    // --- тип действия: как Action Type и Control Type ----------------------------------------------------
    public static readonly string[] ActionTypes = ["Value", "Button", "PassThrough"];

    /// <summary>Control Type, как в Input System → во что превращается значение у нас; null — у движка пока нет (VR).</summary>
    public static readonly IReadOnlyDictionary<string, string?> ControlTypes = new Dictionary<string, string?>
    {
        ["Any"] = "Vector2", ["Analog"] = "Axis", ["Axis"] = "Axis", ["Bone"] = null, ["Button"] = "Axis", ["Delta"] = "Vector2", ["Digital"] = "Axis",
        ["Double"] = "Axis", ["Dpad"] = "Vector2", ["Eyes"] = null, ["Integer"] = "Integer", ["Key"] = "Axis", ["Pose"] = null, ["Quaternion"] = "Quaternion",
        ["Stick"] = "Vector2", ["Touch"] = "Vector2", ["TouchPhase"] = "Integer", ["TouchPress"] = "Axis", ["Vector2"] = "Vector2", ["Vector3"] = "Vector3",
    };

    public static string ActionType(JsonObject action) => Text(action["type"]) == "Button" ? "Button" : Truthy(action["pass"]) ? "PassThrough" : "Value";

    /// <summary>Что выбрано в Control Type; у старых действий — по типу значения.</summary>
    public static string ControlType(JsonObject action)
    {
        var chosen = Text(action["control"]);
        var type = Text(action["type"]) ?? "";
        if (chosen is not null && ControlTypes.TryGetValue(chosen, out var value) && value == type) return chosen;
        return ControlTypes.ContainsKey(type) ? type : "Vector2";
    }

    /// <summary>Действие с новыми Action Type и Control Type. Кнопка — тип Button; Value и Pass Through — тип значения.</summary>
    public static JsonObject WithTypes(JsonObject action, string kind, string control)
    {
        var fresh = new JsonObject();
        foreach (var (k, v) in action)
            if (k is not ("pass" or "control")) fresh[k] = v?.DeepClone();
        fresh["type"] = kind == "Button" ? "Button" : ControlTypes.GetValueOrDefault(control) ?? "Vector2";
        if (kind != "Button") fresh["control"] = control;
        if (kind == "PassThrough") fresh["pass"] = true;
        return fresh;
    }
}
