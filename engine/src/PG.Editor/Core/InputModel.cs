using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PG.Editor.Core;

/// <summary>
/// Управление игрой (перенос с editor core/input/input_model.py и input_controls.py): действия, файл Input.pginput и код
/// C# (struct GameInput), который по ним пишется; устройства и их кнопки — из data/generated/input_controls.json.
/// </summary>
public static partial class InputModel
{
    public const string File = "Input.pginput", FirstMap = "Game";
    public const int Format = 1;

    /// <summary>Тип → (тип C#, чтение).</summary>
    public static readonly IReadOnlyDictionary<string, (string CSharp, string Read)> Types = new Dictionary<string, (string, string)>
    {
        ["Button"] = ("ButtonControl", "Button"), ["Axis"] = ("float", "Axis"), ["Vector2"] = ("Vector2", "Vector"),
        ["Vector3"] = ("Vector3", "Vector3"), ["Quaternion"] = ("Quaternion", "Rotation"), ["Integer"] = ("int", "Integer"),
    };

    private static readonly string[] Reserved = ["Device", "Read"];

    private static JsonObject Control(string path) => new() { ["kind"] = "control", ["path"] = path };

    private static JsonObject Keys(string up, string down, string left, string right) => new() { ["kind"] = "keys", ["up"] = up, ["down"] = down, ["left"] = left, ["right"] = right };

    /// <summary>Управление нового проекта.</summary>
    public static JsonObject Defaults()
    {
        var look = Control("Mouse/Delta");
        look["scale"] = .1;
        var actions = new (string Name, string Kind, JsonObject[] Bindings)[]
        {
            ("Move", "Vector2", [Keys("Key/W", "Key/S", "Key/A", "Key/D"), Keys("Key/Up", "Key/Down", "Key/Left", "Key/Right"), Control("Pad/LeftStick"), Control("Pad/DPad")]),
            ("Look", "Vector2", [look, Control("Pad/RightStick")]),
            ("Jump", "Button", [Control("Key/Space"), Control("Pad/South")]),
            ("Attack", "Button", [Control("Mouse/Left"), Control("Pad/West")]),
            ("Interact", "Button", [Control("Key/E"), Control("Pad/North")]),
            ("Sprint", "Button", [Control("Key/Shift"), Control("Pad/LeftStickPress")]),
            ("Dash", "Button", [Control("Key/Q"), Control("Pad/East")]),
            ("Glide", "Button", [Control("Key/Space"), Control("Pad/South")]),             // полёт пегаса: парить — та же кнопка, что прыжок
            ("FlyUp", "Button", [Control("Key/R"), Control("Pad/LeftShoulder")]),
            ("FlyDown", "Button", [Control("Key/C"), Control("Pad/LeftTrigger")]),
            ("Pause", "Button", [Control("Key/Escape"), Control("Pad/Start")]),
        };
        var result = new JsonObject();
        for (int n = 0; n < actions.Length; n++)
        {
            var action = new JsonObject { ["name"] = actions[n].Name, ["type"] = actions[n].Kind, ["order"] = n, ["bindings"] = new JsonArray([.. actions[n].Bindings]) };
            result[n.ToString(System.Globalization.CultureInfo.InvariantCulture)] = InputBindings.UpgradedAction(action);
        }
        return result;
    }

    public static string MapOf(JsonObject action) => (string?)action["map"] ?? FirstMap;

    private static double Order(JsonObject a) => Section.Number(a["order"]) ?? 0;

    public static List<JsonObject> Ordered(JsonObject items) => [.. items.Select(e => (JsonObject)e.Value!).OrderBy(Order)];

    /// <summary>Наборы действий по порядку; первый включён с начала игры.</summary>
    public static List<string> Maps(JsonObject items)
    {
        var maps = Ordered(items).Select(MapOf).Distinct().ToList();
        return maps.Count > 0 ? maps : [FirstMap];
    }

    [GeneratedRegex("^[A-Z][A-Za-z0-9]*$")]
    private static partial Regex Word();

    public static bool ValidName(string name, IEnumerable<string> others) => Word().IsMatch(name) && !Reserved.Contains(name) && !others.Contains(name);

    /// <summary>Испорчено — FormatException.</summary>
    public static void Repair(JsonObject items)
    {
        foreach (var (_, node) in items)
        {
            var item = node as JsonObject ?? throw new FormatException("action is not an object");
            if (!item.ContainsKey("name")) throw new FormatException("action without name");
            if (item["name"] is not JsonValue n || !n.TryGetValue<string>(out _)) item["name"] = item["name"]?.ToJsonString() ?? "None";
            if (!item.ContainsKey("order")) item["order"] = 0;
            if (item.ContainsKey("map") && (item["map"] is not JsonValue m || !m.TryGetValue<string>(out _))) throw new FormatException("bad map");
            if ((string?)(item["type"] as JsonValue) is not { } type || !Types.ContainsKey(type)) throw new FormatException("bad type");
            if (item["bindings"] is not JsonArray list || !list.All(b => b is JsonObject o && o.ContainsKey("kind"))) throw new FormatException("bad bindings");
        }
    }

    /// <summary>struct GameInput: по нему подсказывают действия, а опечатку ловит компилятор.</summary>
    public static string CSharp(JsonObject items)
    {
        var fields = new System.Text.StringBuilder();
        var reads = new System.Text.StringBuilder();
        foreach (var action in Ordered(items))
        {
            var name = (string)action["name"]!;
            if (!ValidName(name, [])) continue;
            var (kind, read) = Types[(string)action["type"]!];
            fields.Append($"    public {kind} {name};\n");
            reads.Append($"        {name} = actions.{read}(\"{name}\"),\n");
        }
        var sets = string.Concat(Maps(items).Where(m => ValidName(m, [])).Select(m => $"    public const string {m} = \"{m}\";\n"));
        return "// Написано редактором по вкладке «Управление». Не править: файл перезаписывается.\n#nullable enable\n\n"
            + "/// <summary>Управление игры. В системе: <c>in GameInput input</c>.</summary>\n"
            + "public struct GameInput : PG.IGameInput<GameInput>\n{\n" + fields
            + "\n    /// <summary>Чем играют сейчас: клавиатура, Xbox, PlayStation…</summary>\n    public PG.DeviceKind Device;\n\n"
            + "    public static GameInput Read(PG.InputActions actions) => new()\n    {\n"
            + reads + "        Device = actions.Now.Device,\n    };\n}\n\n"
            + "/// <summary>Наборы действий: <c>Controls.Use(InputMaps.Menu);</c></summary>\npublic static class InputMaps\n{\n" + sets + "}\n";
    }

    /// <summary>Действия проекта; файла нет — обычный набор. Испорчен — FormatException.</summary>
    public static JsonObject Load(string project)
    {
        var path = Path.Combine(ProjectLayout.SettingsOf(project), File);
        if (!System.IO.File.Exists(path)) return Defaults();
        var items = new JsonObject();
        try
        {
            var list = JsonNode.Parse(System.IO.File.ReadAllText(path))!["actions"]!.AsArray();
            for (int n = 0; n < list.Count; n++)
            {
                var action = (JsonObject)list[n]!.DeepClone();
                action["order"] = n;
                items[n.ToString(System.Globalization.CultureInfo.InvariantCulture)] = action;
            }
            Repair(items);
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidCastException or InvalidOperationException or NullReferenceException)
        {
            throw new FormatException($"bad input file: {e.Message}", e);
        }
        var result = new JsonObject();
        foreach (var (key, action) in items) result[key] = InputBindings.UpgradedAction((JsonObject)action!);       // старые ключи — в списки
        return result;
    }

    public static void Save(string project, JsonObject items)
    {
        if (items.Count == 0) return;
        var actions = new JsonArray();
        foreach (var action in Ordered(items))
        {
            var copy = new JsonObject();
            foreach (var (k, v) in action)
                if (k != "order") copy[k] = v?.DeepClone();
            actions.Add(copy);
        }
        var path = Path.Combine(ProjectLayout.SettingsOf(project), File);
        System.IO.File.WriteAllText(path + ".saving", PyJson.Write(new JsonObject { ["format"] = Format, ["actions"] = actions }), new System.Text.UTF8Encoding(false));
        System.IO.File.Move(path + ".saving", path, overwrite: true);
        WriteCode(project, items);
    }

    public static void WriteCode(string project, JsonObject items)
    {
        var path = Path.Combine(ProjectLayout.LibraryOf(project), "GameInput.g.cs");
        var text = CSharp(items);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (!System.IO.File.Exists(path) || System.IO.File.ReadAllText(path) != text) System.IO.File.WriteAllText(path, text);   // лишняя запись — лишняя пересборка
    }

    // --- устройства (input_controls.json) ------------------------------------------------------------
    /// <summary>Тип действия → какие виды кнопок ему подходят, лучшие первыми.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Fits = new Dictionary<string, string[]>
    {
        ["Button"] = ["button", "axis"], ["Axis"] = ["axis", "button", "vector"], ["Vector2"] = ["vector", "axis"],
        ["Vector3"] = ["vector3", "vector"], ["Quaternion"] = ["quaternion"], ["Integer"] = ["integer", "axis", "button"],
    };

    /// <summary>Вид каждой кнопки и оси: {путь: button | axis | vector…}.</summary>
    public static Dictionary<string, string> ControlKinds(JsonObject controls) =>
        controls["devices"]!.AsArray().SelectMany(d => d!["groups"]!.AsArray()).SelectMany(g => g!["controls"]!.AsArray().Select(c => ((string)c!, (string)g["kind"]!)))
            .GroupBy(p => p.Item1).ToDictionary(g => g.Key, g => g.Last().Item2);

    /// <summary>Из нажатого и сдвинутого разом выбрать одно: для стика — сам стик, а не его ось; для кнопки — кнопку.</summary>
    public static string? Best(IReadOnlyDictionary<string, string> kinds, IEnumerable<string> paths, string? actionType = null)
    {
        var order = actionType is not null && Fits.TryGetValue(actionType, out var fit) ? fit : ["button", "vector", "axis"];
        string Kind(string p) => kinds.GetValueOrDefault(p, "button");
        return paths.Where(p => order.Contains(Kind(p))).OrderBy(p => Array.IndexOf(order, Kind(p))).ThenBy(p => p.Length).FirstOrDefault();
    }
}
