using System.Text.Json.Nodes;

namespace PG.Editor.Core;

/// <summary>
/// Микшер: группы звуков (перенос с editor core/audio_mixer.py). В документе — раздел mixer: {имя группы: настройки};
/// на диске — ProjectSettings/Audio.pgmixer списком. Испорченный файл — обычные группы: игра важнее.
/// </summary>
public static class AudioMixer
{
    public const string File = "Audio.pgmixer", Master = "Master", Usual = "Effects";

    public static JsonObject Defaults() => (JsonObject)JsonNode.Parse("""
        {"parent": "Master", "volume": 1.0, "mute": false, "solo": false, "lowpass": 0.0, "highpass": 0.0, "echo": 0.0, "echo_time": 0.35, "chorus": 0.0,
         "reverb": 0.0, "room_size": 0.5, "room_damp": 0.5, "duck_by": "", "duck_amount": 0.5, "zones": true}
        """)!;

    /// <summary>Эффект → его ручки: (поле, от, до, значение при включении).</summary>
    public static readonly IReadOnlyDictionary<string, (string Field, double From, double To, double On)[]> Effects = new Dictionary<string, (string, double, double, double)[]>
    {
        ["lowpass"] = [("lowpass", 100, 20000, 1500)], ["highpass"] = [("highpass", 20, 8000, 400)],
        ["echo"] = [("echo", 0, 1, .4), ("echo_time", .05, 1.5, .35)], ["chorus"] = [("chorus", 0, 1, .5)],
        ["reverb"] = [("reverb", 0, 1, .4), ("room_size", 0, 1, .6), ("room_damp", 0, 1, .5)], ["duck"] = [("duck_amount", 0, 1, .5)],
    };

    /// <summary>{**DEFAULTS, "order": order, **values}.</summary>
    private static JsonObject Group(JsonNode order, params (string, JsonNode?)[] values) => Records.With(Records.With(Defaults(), ("order", order)), values);

    public static JsonObject Standard() => new()
    {
        [Master] = Group(0, ("parent", ""), ("zones", false)), ["Music"] = Group(1, ("zones", false), ("duck_by", "Voice")),
        [Usual] = Group(2), ["Voice"] = Group(3), ["UI"] = Group(4, ("zones", false)),
    };

    private static string Kind(JsonNode? n) => n switch
    {
        null => "none", JsonObject => "dict", JsonArray => "list",
        JsonValue v => v.GetValueKind() switch
        {
            System.Text.Json.JsonValueKind.String => "str",
            System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False => "bool",
            System.Text.Json.JsonValueKind.Number => v.ToJsonString().IndexOfAny(['.', 'e', 'E']) < 0 ? "int" : "float",
            _ => "none",
        },
        _ => "none",
    };

    public static JsonObject Load(string? project)
    {
        JsonNode? raw = null;
        if (project is not null)
            try { raw = JsonNode.Parse(System.IO.File.ReadAllText(Path.Combine(ProjectLayout.SettingsOf(project), File))); }
            catch (Exception e) when (e is IOException or System.Text.Json.JsonException or UnauthorizedAccessException) { }
        var groups = new JsonObject();
        if (raw is JsonArray list)
            for (int n = 0; n < list.Count; n++)
            {
                if (list[n] is not JsonObject one || Records.Text(one["name"]) is not { Length: > 0 } name) continue;
                var values = Defaults().Where(d => one.ContainsKey(d.Key) && (Kind(one[d.Key]) == Kind(d.Value) || Kind(d.Value) == "float" && Kind(one[d.Key]) == "int"))
                    .Select(d => (d.Key, one[d.Key]?.DeepClone())).ToArray();
                groups[name] = Group(n, values);
            }
        if (!groups.ContainsKey(Master)) return Standard();
        foreach (var (name, node) in groups)
        {
            var parent = (string)node!["parent"]!;
            if (name != Master && (!groups.ContainsKey(parent) || Above(groups, parent).Contains(name))) node["parent"] = Master;
        }
        groups[Master]!["parent"] = "";
        return groups;
    }

    /// <summary>Группа и все, в кого она сходится.</summary>
    private static List<string> Above(JsonObject groups, string name)
    {
        var seen = new List<string>();
        while (groups.ContainsKey(name) && !seen.Contains(name))
        {
            seen.Add(name);
            name = (string)groups[name]!["parent"]!;
        }
        return seen;
    }

    public static List<string> Names(JsonObject groups) => [.. groups.Select(g => g.Key).OrderBy(n => Section.Number(groups[n]!["order"]) ?? 0)];

    /// <summary>Для файла и движка: список групп по порядку, без order.</summary>
    public static JsonArray AsList(JsonObject groups) =>
        [.. Names(groups).Select(n =>
        {
            var one = new JsonObject { ["name"] = n };
            foreach (var (k, v) in groups[n]!.Map()) if (k != "order") one[k] = v?.DeepClone();
            return (JsonNode)one;
        })];

    public static void Save(string project, JsonObject groups) => ProjectJson.Write(Path.Combine(ProjectLayout.SettingsOf(project), File), AsList(groups));

    public static bool IsOn(JsonObject group, string effect) => effect == "duck" ? (Records.Text(group["duck_by"]) ?? "").Length > 0 : Section.Number(group[effect]) > 0;

    /// <summary>Новая группа; имя, если занято, получает номер.</summary>
    public static string Add(Document doc, string name)
    {
        var groups = doc.Data["mixer"];
        var free = name;
        for (int n = 2; groups.ContainsKey(free); n++) free = $"{name} {n}";
        doc.Edit("mixer.add", "mixer", new Dictionary<string, JsonObject?> { [free] = Group(Document.OrderValue(doc.NextOrder("mixer"), doc.WholeOrders("mixer"))) });
        return free;
    }

    public static void Remove(Document doc, string name)
    {
        var groups = doc.Data["mixer"];
        if (name == Master) return;
        var parent = groups[name]!["parent"]!.DeepClone();
        var changes = new Dictionary<string, JsonObject?>();
        foreach (var (n, g) in groups)
            if (Records.Text(g!["parent"]) == name) changes[n] = Records.With(g.Map(), ("parent", parent));
        foreach (var (n, g) in groups)
            if (Records.Text(g!["duck_by"]) == name) changes[n] = Records.With(changes.TryGetValue(n, out var c) ? c! : g.Map(), ("duck_by", ""));
        changes[name] = null;
        doc.Edit("mixer.remove", "mixer", changes);
    }

    public static void Change(Document doc, string name, JsonObject values, object? merge = null) =>
        doc.Edit("mixer.change", "mixer", new Dictionary<string, JsonObject?> { [name] = Records.Merge(doc.Data["mixer"][name]!.Map(), values) }, merge);
}
