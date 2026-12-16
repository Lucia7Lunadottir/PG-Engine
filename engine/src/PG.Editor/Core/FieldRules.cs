using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PG.Editor.Core;

/// <summary>
/// Правила для полей и проводов (перенос с editor core/field_rules.py): подпись поля, видно ли оно сейчас, подходит ли
/// значение из файла, можно ли соединить два кружка графа. Значения по умолчанию и заполнение — SchemaRules.DefaultsOf/Fill.
/// Поле — запись из data/generated: {kind, default, when?, unless?, keep?}.
/// </summary>
public static partial class FieldRules
{
    [GeneratedRegex("(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])")]
    private static partial Regex Words();

    /// <summary>WalkSpeed → Walk Speed; anchor_x → Anchor X.</summary>
    public static string Label(string name)
    {
        if (name.Any(char.IsLetter) && !name.Any(char.IsUpper))
            return Regex.Replace(name.Replace('_', ' '), @"\b\p{L}", m => m.Value.ToUpperInvariant());
        return Words().Replace(name, " ");
    }

    private static bool In(JsonNode? value, JsonNode? list) => list is JsonArray a && a.Any(v => JsonNode.DeepEquals(v, value));

    /// <summary>Нужно ли сейчас это поле: угол конуса есть только у прожектора.</summary>
    public static bool Visible(string name, JsonObject field, JsonObject values)
    {
        var value = values.ContainsKey(name) ? values[name] : field["default"];
        if (field["keep"] is JsonValue keep && (bool)keep && !JsonNode.DeepEquals(value, field["default"])) return true;
        if ((field["unless"] as JsonObject ?? []).Any(u => In(values[u.Key], u.Value))) return false;
        return (field["when"] as JsonObject ?? []).All(w => In(values[w.Key], w.Value));
    }

    private static readonly HashSet<(string, string)> Convertible =
    [
        ("float", "string"), ("bool", "string"), ("vector3", "string"), ("object", "string"), ("color", "string"),
        ("bool", "float"), ("float", "bool"), ("string", "float"), ("string", "bool"),
    ];

    /// <summary>Можно ли соединить кружки: число — к вектору, «any» подстраивается, провод «Логики» сам переводит тип.</summary>
    public static bool Compatible(string source, string target)
    {
        if (source == "wire" || target == "wire") return true;
        if (source == "flow" || target == "flow") return source == target;
        if (source == "object" && target == "vector3") return true;
        if (Convertible.Contains((source, target)) || source == target) return true;
        if (source == "any" || target == "any") return source is not ("texture" or "particles") && target is not ("texture" or "particles");
        return source == "float" && target is "vec2" or "vec3" or "vec4" or "vector3";
    }
}

/// <summary>
/// Правка открытого клипа через документ (перенос с editor core/anim/anim_editing.py): у каждой своя отмена;
/// правки одного ключа подряд склеиваются в одну.
/// </summary>
public sealed class ClipEditing(Document doc)
{
    public string Key { get; set; } = "";

    public JsonObject? Clip => doc.Data["clips"][Key] as JsonObject;

    private void Write(JsonObject clip, object? merge = null) =>
        doc.Edit("anim.edit", "clips", new Dictionary<string, JsonObject?> { [Key] = clip }, merge);

    public void Change(JsonObject values)
    {
        if (Clip is { } clip) Write(Records.Merge(clip, values), "anim|" + string.Join("|", values.Select(v => v.Key)));
    }

    public void SetValue((string Kind, string Target)? target, double time, JsonNode? value, object? merge = null)
    {
        if (Clip is { } clip && target is { } t)
            Write(AnimClip.SetKey(clip, t.Kind, t.Target, time, value), merge ?? $"key|{t.Kind}|{t.Target}|{Math.Round(time, 3)}");
    }

    /// <summary>Несколько ключей разом — одна правка (Auto IK поворачивает всю цепочку).</summary>
    public void SetValues(IReadOnlyList<((string Kind, string Target) Target, JsonNode? Value)> values, double time, object? merge)
    {
        if (Clip is not { } clip || values.Count == 0) return;
        foreach (var (t, v) in values) clip = AnimClip.SetKey(clip, t.Kind, t.Target, time, v);
        Write(clip, merge);
    }

    /// <summary>Запомнить выбранную кость или то, как объект стоит сейчас в сцене (place — его Transform).</summary>
    public void AddKey((string Kind, string Target)? target, double time, JsonObject place)
    {
        var clip = Clip!;
        if (target is { } t && !AnimClip.Object.Contains(t.Kind))
        {
            Write(AnimClip.SetKey(clip, t.Kind, t.Target, time, AnimClip.Sample(clip, t.Kind, t.Target, time)));
            return;
        }
        var path = target?.Target ?? "";
        foreach (var kind in AnimClip.Object) clip = AnimClip.SetKey(clip, kind, path, time, place[kind]?.DeepClone());
        Write(clip);
    }

    public JsonArray Keys((string Kind, string Target)? target) =>
        Clip is { } clip && target is { } t && AnimClip.Find(clip, t.Kind, t.Target) is { } track ? track["keys"]!.AsArray() : [];

    public void SetMode((string Kind, string Target) t, double time, JsonNode? mode, object? merge = null) => Write(AnimClip.SetMode(Clip!, t.Kind, t.Target, time, mode), merge);

    /// <summary>Ключ тянут по кривой: меняются и время, и значение.</summary>
    public void DragKey((string Kind, string Target) t, double old, double fresh, JsonNode? value, object? merge) =>
        Write(AnimClip.SetKey(AnimClip.MoveKey(Clip!, t.Kind, t.Target, old, fresh), t.Kind, t.Target, fresh, value), merge);

    public void DropKey((string Kind, string Target) t, double time) => Write(AnimClip.RemoveKey(Clip!, t.Kind, t.Target, time));

    public (string Kind, string Target)? TargetOf(int row) =>
        Clip?["tracks"] is JsonArray tracks && row < tracks.Count ? (Records.Text(tracks[row]!["kind"])!, Records.Text(tracks[row]!["target"]) ?? "") : null;

    public void MoveKey(int row, double old, double fresh)
    {
        if (TargetOf(row) is { } t) Write(AnimClip.MoveKey(Clip!, t.Kind, t.Target, old, fresh));
    }

    public void RemoveKey(int row, double time)
    {
        if (TargetOf(row) is { } t) Write(AnimClip.RemoveKey(Clip!, t.Kind, t.Target, time));
    }
}

/// <summary>
/// Что движок нашёл в скелете модели сам: тип (пони, человек…) и цепочки костей (перенос с editor core/anim/rigs.py).
/// </summary>
public sealed class Rigs
{
    public static readonly string[] Kinds = ["Pony", "Humanoid", "Quadruped", "Bird", "Generic"];
    private static readonly string[] Body = ["Spine", "Neck", "Head"], Four = ["LeftArm", "RightArm", "LeftLeg", "RightLeg"];

    /// <summary>Какие цепочки нужны виду скелета — как RigMap.Needs в движке.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Needs = new Dictionary<string, string[]>
    {
        ["Pony"] = [.. Body, "Tail", .. Four], ["Quadruped"] = [.. Body, "Tail", .. Four], ["Humanoid"] = [.. Body, .. Four],
        ["Bird"] = [.. Body, "LeftWing", "RightWing", "LeftLeg", "RightLeg"], ["Generic"] = [],
    };

    private readonly Dictionary<string, JsonObject> rigs = [];

    /// <summary>Модель, про скелет которой стало известно.</summary>
    public event Action<string>? Learned;

    /// <summary>Попросить движок рассказать о скелете модели.</summary>
    public Action<string>? Ask { get; set; }

    public void Learn(string model, JsonObject? rig)
    {
        if (rig is null || rig.Count == 0) return;
        rigs[model] = rig;
        Learned?.Invoke(model);
    }

    /// <summary>{kind, chains} или null — движок ещё не рассказал (тогда просим).</summary>
    public JsonObject? Of(string model)
    {
        if (!rigs.ContainsKey(model) && model.Length > 0) Ask?.Invoke(model);
        return rigs.GetValueOrDefault(model);
    }

    /// <summary>Модель объекта или первого из его детей (персонаж часто — пустой объект с моделью внутри).</summary>
    public static string? ModelOf(JsonObject scene, string item)
    {
        bool Inside(string key)
        {
            for (var k = Records.Text(scene[key]?["parent"]); k is not null; k = Records.Text(scene[k]?["parent"]))
                if (k == item) return true;
            return false;
        }
        return new[] { item }.Concat(scene.Select(e => e.Key).Where(Inside))
            .Select(k => Records.Text(scene[k]?["components"]?["MeshRenderer"]?["Model"])).FirstOrDefault(m => !string.IsNullOrEmpty(m));
    }
}

/// <summary>
/// Файл .pgtimeline для ручек конца Tween в «Сцене» (перенос с editor core/anim/tween_clip.py). Отмену ведёт окно Timeline:
/// оно видит, что файл поменялся. Пишется целиком и подменой — окно не прочтёт его наполовину записанным.
/// </summary>
public sealed class TimelineFile
{
    private static readonly Dictionary<string, string> Parts = new() { ["move"] = "position", ["turn"] = "rotation", ["resize"] = "scale" };
    private static readonly Dictionary<string, double[]> Usual = new() { ["position"] = [0, 1, 0], ["rotation"] = [0, 0, 0], ["scale"] = [1, 1, 1] };

    public string Path { get; }
    public JsonObject Data { get; }

    public TimelineFile(string path)
    {
        Path = path;
        JsonObject? read = null;
        try { read = JsonNode.Parse(File.ReadAllText(path)) as JsonObject; }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException) { }
        Data = read ?? new JsonObject { ["format"] = 1 };
        if (Data["tracks"] is not JsonArray) Data["tracks"] = new JsonArray();
    }

    public JsonArray Tracks => Data["tracks"]!.AsArray();

    public static JsonArray Spots(JsonObject track)
    {
        if (track["clips"] is not JsonArray clips) track["clips"] = clips = [];
        return clips;
    }

    /// <summary>Записать поле клипа Tween так, как его правят «Свойства»: «куда» — внутри to, галочки добавляют или убирают часть.</summary>
    public static void Put(JsonObject clip, string name, JsonNode? value)
    {
        if (clip["to"] is not JsonObject to) clip["to"] = to = [];
        if (Parts.TryGetValue(name, out var part))
        {
            if (value is JsonValue v && v.TryGetValue<bool>(out var on) && on)
            {
                if (!to.ContainsKey(part)) to[part] = new JsonArray([.. Usual[part].Select(n => (JsonNode)n)]);
            }
            else to.Remove(part);
        }
        else if (Usual.ContainsKey(name)) to[name] = value?.DeepClone();
        else clip[name] = value?.DeepClone();
    }

    public void Write()
    {
        var draft = Path + ".saving";
        File.WriteAllText(draft, Data.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        File.Move(draft, Path, true);
    }
}
