using System.Text.Json;
using System.Text.Json.Nodes;
using PG.Editor.Animation;
using static PG.Editor.Core.Records;

namespace PG.Editor.Core;

/// <summary>
/// Анимация, сделанная в редакторе, .pganim (перенос с editor core/anim/anim_clip.py). Записи неизменяемые: каждая
/// функция возвращает новый клип. {"length", "loop", "smooth", "tracks": [{"kind", "target", "keys": [[время, значение, вид?]]}]}.
/// Кривые между ключами — те же, что рисует окно «Анимация» (<see cref="ClipCurves"/>).
/// </summary>
public static class AnimClip
{
    public const string Suffix = ".pganim";
    public static readonly string[] Object = ["Position", "Rotation", "Scale"];
    public static readonly string[] Bones = ["Turn", "Place"];
    public static readonly string[] UnityBones = ["BoneRotation", "BonePosition", "BoneScale"];
    public static readonly string[] Kinds = [.. Object, .. Bones, .. UnityBones, "Shape", "Event", "Field"];
    private static readonly string[] Numbers = ["Shape", "Event"];
    public static readonly string[] Modes = ["auto", "linear", "step"];
    public const double Same = 1.0 / 60;                // ключи ближе этого — один и тот же
    private static readonly string[] Switches = ["Active", "Enabled"];      // галочки: ключ — ступенькой, как bool в Unity

    public static JsonObject Empty() => new() { ["length"] = 1.0, ["loop"] = true, ["smooth"] = true, ["tracks"] = new JsonArray() };

    /// <summary>Значение, когда ничего не делаем.</summary>
    public static JsonNode Rest(string kind) =>
        Numbers.Contains(kind) || kind == "Field" ? 0.0 : kind is "Scale" or "BoneScale" ? new JsonArray(1.0, 1.0, 1.0) : new JsonArray(0.0, 0.0, 0.0);

    private static bool IsNumber(JsonNode? n) => n is JsonValue v && v.GetValueKind() == JsonValueKind.Number;

    private static bool Like(JsonNode? a, JsonNode? b) =>
        IsNumber(a) && IsNumber(b) || a is JsonArray x && b is JsonArray y && x.Count == y.Count && x.All(IsNumber);

    private static bool Good(string kind, JsonNode? key)
    {
        if (key is not JsonArray k || k.Count is not (2 or 3) || !IsNumber(k[0]) || Section.Number(k[0]) < 0) return false;
        if (k.Count == 3 && !(Text(k[2]) is { } m && Modes.Contains(m)) && !(k[2] is JsonObject d && Like(d["in"], k[1]) && Like(d["out"], k[1]))) return false;
        var value = k[1];
        if (kind == "Field" && (IsNumber(value) || Text(value) is not null || value is JsonArray two && two.Count == 2 && two.All(IsNumber))) return true;
        return Numbers.Contains(kind) ? IsNumber(value) : value is JsonArray three && three.Count == 3 && three.All(IsNumber);
    }

    private static double Time(JsonNode? key) => Section.Number(key![0])!.Value;

    /// <summary>Испорчен — FormatException; плохие дорожки и ключи просто пропускаются.</summary>
    public static JsonObject Load(string path)
    {
        JsonObject raw;
        try
        {
            raw = JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? throw new FormatException("bad animation");
        }
        catch (JsonException e)
        {
            throw new FormatException("bad animation", e);
        }
        var clip = Empty();
        if (Section.Number(raw["length"]) is { } length && length > 0 && length <= 600) clip["length"] = length;
        foreach (var name in new[] { "loop", "smooth" })
            if (raw[name] is JsonValue b && b.TryGetValue<bool>(out var flag)) clip[name] = flag;
        if (Text(raw["from"]) == "unity") clip["from"] = "unity";
        var tracks = clip["tracks"]!.AsArray();
        foreach (var node in raw["tracks"] as JsonArray ?? [])
        {
            if (node is not JsonObject track || Text(track["kind"]) is not { } kind || !Kinds.Contains(kind) || Text(track["target"]) is not { } target) continue;
            var keys = (track["keys"] as JsonArray ?? []).Where(k => Good(kind, k)).OrderBy(Time).Select(k => k!.DeepClone()).ToList();
            if (keys.Count > 0) tracks.Add(new JsonObject { ["kind"] = kind, ["target"] = target, ["keys"] = new JsonArray([.. keys]) });
        }
        return clip;
    }

    public static JsonObject? Find(JsonObject clip, string kind, string target) =>
        clip["tracks"]!.AsArray().OfType<JsonObject>().FirstOrDefault(t => Text(t["kind"]) == kind && Text(t["target"]) == target);

    private static List<JsonNode> Keys(JsonObject? track) => track is null ? [] : [.. track["keys"]!.AsArray().Select(k => k!)];

    /// <summary>Клип с новыми ключами дорожки; без ключей дорожка исчезает.</summary>
    private static JsonObject With(JsonObject clip, string kind, string target, IEnumerable<JsonNode> keys)
    {
        var list = keys.Select(k => k.DeepClone()).OrderBy(Time).ToList();
        bool Mine(JsonNode? t) => Text(t!["kind"]) == kind && Text(t["target"]) == target;
        var fresh = new JsonObject { ["kind"] = kind, ["target"] = target, ["keys"] = new JsonArray([.. list]) };
        var tracks = new JsonArray();
        foreach (var t in clip["tracks"]!.AsArray())
            if (!Mine(t)) tracks.Add(t!.DeepClone());
            else if (list.Count > 0) tracks.Add(fresh.DeepClone());
        if (Find(clip, kind, target) is null && list.Count > 0) tracks.Add(fresh);
        return Records.With(clip, ("tracks", tracks));
    }

    private static JsonArray Key(double time, JsonNode? value, IEnumerable<JsonNode?> mode) => new([JsonValue.Create(time), value?.DeepClone(), .. mode.Select(m => m?.DeepClone())]);

    public static JsonObject SetKey(JsonObject clip, string kind, string target, double time, JsonNode? value)
    {
        var keys = Keys(Find(clip, kind, target));
        var old = keys.FirstOrDefault(k => Math.Abs(Time(k) - time) <= Same);
        var rest = keys.Where(k => Math.Abs(Time(k) - time) > Same).ToList();
        IEnumerable<JsonNode?> mode = old is JsonArray o && o.Count > 2 ? o.Skip(2)
            : kind == "Field" && Switches.Contains(target[(target.LastIndexOf('.') + 1)..]) ? [JsonValue.Create("step")] : [];
        return With(clip, kind, target, [.. rest, Key(Math.Round(time, 4, MidpointRounding.ToEven), value, mode)]);
    }

    /// <summary>Вид кривой в ключе: "" (null) — обычный, «auto», «linear», «step» или {"in", "out"}.</summary>
    public static JsonObject SetMode(JsonObject clip, string kind, string target, double time, JsonNode? mode)
    {
        if (Find(clip, kind, target) is not { } track) return clip;
        bool Empty(JsonNode? m) => m is null || Text(m) == "";
        return With(clip, kind, target, Keys(track).Select(k => Math.Abs(Time(k) - time) < 1e-6
            ? (JsonNode)new JsonArray([k[0]!.DeepClone(), k[1]?.DeepClone(), .. Empty(mode) ? Array.Empty<JsonNode?>() : [mode!.DeepClone()]]) : k));
    }

    public static JsonObject RemoveKey(JsonObject clip, string kind, string target, double time) =>
        Find(clip, kind, target) is { } track ? With(clip, kind, target, Keys(track).Where(k => Math.Abs(Time(k) - time) > 1e-6)) : clip;

    public static JsonObject MoveKey(JsonObject clip, string kind, string target, double old, double fresh)
    {
        var keys = Keys(Find(clip, kind, target));
        var key = keys.FirstOrDefault(k => Math.Abs(Time(k) - old) < 1e-6);
        if (key is null) return clip;
        fresh = Math.Max(0, fresh);
        var moved = new JsonArray([JsonValue.Create(Math.Round(fresh, 4, MidpointRounding.ToEven)), .. key.AsArray().Skip(1).Select(x => x?.DeepClone())]);
        return With(clip, kind, target, [.. keys.Where(k => !ReferenceEquals(k, key) && Math.Abs(Time(k) - fresh) > Same), moved]);
    }

    /// <summary>Значение дорожки в этот момент (число, три числа или текст).</summary>
    public static JsonNode? Sample(JsonObject clip, string kind, string target, double time)
    {
        if (Find(clip, kind, target) is not { } track) return Rest(kind);
        var raw = Keys(track);
        if (time <= Time(raw[0])) return raw[0][1]?.DeepClone();
        var keys = raw.Select(k => CurveKey.Read(JsonSerializer.SerializeToElement(k))).ToList();
        for (int n = 0; n < raw.Count - 1; n++)
        {
            if (time > Time(raw[n + 1])) continue;
            var (va, vb) = (raw[n][1], raw[n + 1][1]);
            double t = Time(raw[n + 1]) > Time(raw[n]) ? (time - Time(raw[n])) / (Time(raw[n + 1]) - Time(raw[n])) : 1.0;
            if (Text(va) is not null || Text(vb) is not null) return (t >= 1 ? vb : va)?.DeepClone();
            var mixed = ClipCurves.Curve(keys, n, time, clip["smooth"] is JsonValue s && s.TryGetValue<bool>(out var smooth) ? smooth : true);
            return va is JsonArray ? new JsonArray([.. mixed.Select(v => (JsonNode)v)]) : JsonValue.Create(mixed[0]);
        }
        return raw[^1][1]?.DeepClone();
    }
}
