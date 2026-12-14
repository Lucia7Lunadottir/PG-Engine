using System.Numerics;
using System.Text.Json;

namespace PG.Core.Animation;

/// <summary>
/// Анимации, сделанные в окне «Анимация»: файлы .pganim.
/// {"length": 1, "loop": true, "smooth": true, "tracks": [{"kind": "Turn", "target": "Head", "keys": [[0, [0,0,0]], …]}]}
/// Turn — на сколько градусов повернуть кость от её обычной позы, Place — на сколько сдвинуть её от обычного места;
/// Position, Rotation и Scale — сам объект (target пуст) или его ребёнок (target — путь «Wing/Feather»); Shape — мимика; Event — событие с именем target; Field — поле компонента.
/// Из .anim (<see cref="UnityClipToPg"/>, "from": "unity"): BoneRotation, BonePosition, BoneScale — сама поза кости по её пути, как в Unity.
/// </summary>
public static class PgClip
{
    private const float LongestClip = 600;

    public static Clip Read(string name, JsonElement json)
    {
        var c = new ComponentReader(json);
        float length = Math.Clamp(c.Float("length", 1), 1f / Clip.Rate, LongestClip);
        bool smooth = c.Bool("smooth", true);
        var bones = new Dictionary<string, ClipTrack>();         // у кости одна дорожка: поворот, сдвиг и размер вместе
        var shapes = new Dictionary<string, float[]>();
        var fields = new Dictionary<string, Vector3[]>();
        var texts = new Dictionary<string, string[]>();
        var events = new List<ClipEvent>();
        ClipTrack own = new("");
        var children = new Dictionary<string, ClipTrack>();      // Position, Rotation, Scale с target — ребёнок по пути
        void Move(string path, Func<ClipTrack, ClipTrack> change)
        {
            if (path.Length == 0) own = change(own);
            else children[path] = change(children.GetValueOrDefault(path) ?? new ClipTrack(path));
        }
        if (json.ValueKind == JsonValueKind.Object && json.TryGetProperty("tracks", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var track in list.EnumerateArray())
            {
                var t = new ComponentReader(track);
                var target = t.Text("target", "");
                if (t.Text("kind", "") == "Field" && Words(track, length) is { } words)
                {
                    texts[target] = words;          // выбор из списка, файл, ссылка — ступеньками
                    continue;
                }
                if (Keys(track) is not { Count: > 0 } keys) continue;
                T[] All<T>(Func<Vector3, T> make) => Enumerable.Range(0, Clip.FramesIn(length)).Select(i => make(At(keys, Clip.TimeOf(i, length), smooth))).ToArray();
                switch (t.Text("kind", ""))
                {
                    case "Turn": Bone(target, b => b with { Turns = All(Euler) }); break;
                    case "Place": Bone(target, b => b with { Moves = All(v => v) }); break;
                    case "BoneRotation": Bone(target, b => b with { Rotations = All(Euler) }); break;
                    case "BonePosition": Bone(target, b => b with { Positions = All(v => v) }); break;
                    case "BoneScale": Bone(target, b => b with { Scales = All(v => v) }); break;
                    case "Shape": shapes[target] = All(v => v.X); break;
                    case "Field": fields[target] = All(v => v); break;
                    case "Event": events.AddRange(keys.Where(k => k.Time <= length).Select(k => new ClipEvent(Math.Max(0, k.Time / length), target))); break;
                    case "Position": Move(target, m => m with { Positions = All(v => v) }); break;
                    case "Rotation": Move(target, m => m with { Rotations = All(Euler) }); break;
                    case "Scale": Move(target, m => m with { Scales = All(v => v) }); break;
                }
            }
        return new Clip(name, length, c.Bool("loop", true), [.. bones.Values]) { Shapes = shapes, Own = own, Children = children, Events = events, Fields = fields, Texts = texts, FromUnity = c.Text("from", "") == "unity" };

        void Bone(string path, Func<ClipTrack, ClipTrack> change) => bones[path] = change(bones.GetValueOrDefault(path) ?? new ClipTrack(path));
    }

    /// <summary>Дорожка со строками: в каждом кадре — значение последнего ключа до него. null — строк в ней нет.</summary>
    private static string[]? Words(JsonElement track, float length)
    {
        if (!track.TryGetProperty("keys", out var all) || all.ValueKind != JsonValueKind.Array) return null;
        var keys = all.EnumerateArray().Where(k => k.ValueKind == JsonValueKind.Array && k.GetArrayLength() >= 2 && k[0].ValueKind == JsonValueKind.Number && k[1].ValueKind == JsonValueKind.String)
            .Select(k => (Time: k[0].GetSingle(), Text: k[1].GetString()!)).OrderBy(k => k.Time).ToList();
        if (keys.Count == 0) return null;
        return [.. Enumerable.Range(0, Clip.FramesIn(length)).Select(i => keys.LastOrDefault(k => k.Time <= Clip.TimeOf(i, length) + 1e-4f, keys[0]).Text)];
    }

    /// <summary>Как в редакторе: сначала вокруг Z, затем X, затем Y.</summary>
    private static Quaternion Euler(Vector3 degrees)
    {
        var r = degrees * (MathF.PI / 180f);
        return Quaternion.CreateFromYawPitchRoll(r.Y, r.X, r.Z);
    }

    /// <summary>Ключ. In и Out — насколько круто кривая входит в него и выходит (единиц в секунду); Step — до следующего ключа не меняется, Straight — идёт прямо.</summary>
    private readonly record struct Key(float Time, Vector3 Value, string Mode, Vector3 In, Vector3 Out);

    private static Vector3? Number(JsonElement v)
    {
        if (v.ValueKind == JsonValueKind.Number) return new Vector3(v.GetSingle());
        if (v.ValueKind != JsonValueKind.Array || v.GetArrayLength() is not (2 or 3) || v.EnumerateArray().Any(n => n.ValueKind != JsonValueKind.Number))
            return null;
        return new Vector3(v[0].GetSingle(), v[1].GetSingle(), v.GetArrayLength() == 3 ? v[2].GetSingle() : 0);
    }

    /// <summary>[время, значение], третьим — "auto", "linear", "step" или {"in", "out"}.</summary>
    private static List<Key>? Keys(JsonElement track)
    {
        if (!track.TryGetProperty("keys", out var all) || all.ValueKind != JsonValueKind.Array) return null;
        var result = new List<Key>();
        foreach (var key in all.EnumerateArray())
        {
            if (key.ValueKind != JsonValueKind.Array || key.GetArrayLength() is not (2 or 3) || key[0].ValueKind != JsonValueKind.Number || Number(key[1]) is not { } value)
                continue;
            var (mode, way, back) = ("", Vector3.Zero, Vector3.Zero);
            if (key.GetArrayLength() == 3 && key[2].ValueKind == JsonValueKind.String)
                mode = key[2].GetString()!;
            else if (key.GetArrayLength() == 3 && key[2].ValueKind == JsonValueKind.Object)
            {
                // "step": true — ступенька, но наклон входа в ключ остаётся (он нужен куску перед ключом)
                mode = key[2].TryGetProperty("step", out var step) && step.ValueKind == JsonValueKind.True ? "step" : "free";
                if (key[2].TryGetProperty("in", out var i)) back = Number(i) ?? default;
                if (key[2].TryGetProperty("out", out var o)) way = Number(o) ?? default;
            }
            result.Add(new Key(key[0].GetSingle(), value, mode, back, way));
        }
        result = [.. result.OrderBy(k => k.Time)];
        for (int n = 0; n < result.Count; n++)
            if (result[n].Mode == "auto")
                result[n] = result[n] with { In = Auto(result, n), Out = Auto(result, n) };
        return result;
    }

    /// <summary>Сама собой: плавно через соседей, но на вершине не перелетает.</summary>
    private static Vector3 Auto(List<Key> keys, int n)
    {
        if (n == 0 || n == keys.Count - 1) return default;
        var (a, b, c) = (keys[n - 1], keys[n], keys[n + 1]);
        float first = b.Time - a.Time, second = c.Time - b.Time;
        if (first < 1e-6f || second < 1e-6f) return default;
        float One(float x, float y, float z)
        {
            float before = (y - x) / first, after = (z - y) / second, most = 3 * Math.Min(Math.Abs(before), Math.Abs(after));
            return before * after <= 0 ? 0 : Math.Clamp((z - x) / (first + second), -most, most);    // круче — кривая перелетит за ключ
        }
        return new(One(a.Value.X, b.Value.X, c.Value.X), One(a.Value.Y, b.Value.Y, c.Value.Y), One(a.Value.Z, b.Value.Z, c.Value.Z));
    }

    private static Vector3 At(List<Key> keys, float time, bool smooth)
    {
        if (time <= keys[0].Time) return keys[0].Value;
        for (int i = 1; i < keys.Count; i++)
        {
            if (time > keys[i].Time) continue;
            var (a, b) = (keys[i - 1], keys[i]);
            float span = b.Time - a.Time, t = span > 1e-6f ? (time - a.Time) / span : 1;
            if (a.Mode == "step") return t >= 1 ? b.Value : a.Value;
            if (a.Mode == "linear" || a.Mode == "" && !smooth) return Vector3.Lerp(a.Value, b.Value, t);
            // кривая Эрмита: проходит через оба ключа с нужным наклоном
            float t2 = t * t, t3 = t2 * t;
            return a.Value * (2 * t3 - 3 * t2 + 1) + a.Out * (span * (t3 - 2 * t2 + t)) + b.Value * (3 * t2 - 2 * t3) + b.In * (span * (t3 - t2));
        }
        return keys[^1].Value;
    }
}
