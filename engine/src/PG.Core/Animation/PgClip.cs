using System.Numerics;
using System.Text.Json;

namespace PG.Core.Animation;

/// <summary>
/// Анимации, сделанные в окне «Анимация»: файлы .pganim.
/// {"length": 1, "loop": true, "smooth": true, "tracks": [{"kind": "Turn", "target": "Head", "keys": [[0, [0,0,0]], …]}]}
/// Turn — на сколько градусов повернуть кость от её обычной позы; Position, Rotation и Scale — сам объект; Shape — мимика; Event — событие с именем target; Field — поле компонента.
/// </summary>
public static class PgClip
{
    private const float LongestClip = 600;

    public static Clip Read(string name, JsonElement json)
    {
        var c = new ComponentReader(json);
        float length = Math.Clamp(c.Float("length", 1), 1f / Clip.Rate, LongestClip);
        bool smooth = c.Bool("smooth", true);
        var tracks = new List<ClipTrack>();
        var shapes = new Dictionary<string, float[]>();
        var fields = new Dictionary<string, Vector3[]>();
        var events = new List<ClipEvent>();
        ClipTrack own = new("");
        if (json.ValueKind == JsonValueKind.Object && json.TryGetProperty("tracks", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var track in list.EnumerateArray())
            {
                var t = new ComponentReader(track);
                var target = t.Text("target", "");
                if (Keys(track) is not { Count: > 0 } keys) continue;
                T[] All<T>(Func<Vector3, T> make) => Enumerable.Range(0, Clip.FramesIn(length)).Select(i => make(At(keys, Clip.TimeOf(i, length), smooth))).ToArray();
                switch (t.Text("kind", ""))
                {
                    case "Turn": tracks.Add(new ClipTrack(target) { Turns = All(Euler) }); break;
                    case "Shape": shapes[target] = All(v => v.X); break;
                    case "Field": fields[target] = All(v => v); break;
                    case "Event": events.AddRange(keys.Where(k => k.Time <= length).Select(k => new ClipEvent(Math.Max(0, k.Time / length), target))); break;
                    case "Position": own = own with { Positions = All(v => v) }; break;
                    case "Rotation": own = own with { Rotations = All(Euler) }; break;
                    case "Scale": own = own with { Scales = All(v => v) }; break;
                }
            }
        return new Clip(name, length, c.Bool("loop", true), tracks) { Shapes = shapes, Own = own, Events = events, Fields = fields };
    }

    /// <summary>Как в редакторе: сначала вокруг Z, затем X, затем Y.</summary>
    private static Quaternion Euler(Vector3 degrees)
    {
        var r = degrees * (MathF.PI / 180f);
        return Quaternion.CreateFromYawPitchRoll(r.Y, r.X, r.Z);
    }

    private static List<(float Time, Vector3 Value)>? Keys(JsonElement track)
    {
        if (!track.TryGetProperty("keys", out var all) || all.ValueKind != JsonValueKind.Array) return null;
        var result = new List<(float, Vector3)>();
        foreach (var key in all.EnumerateArray())
        {
            if (key.ValueKind != JsonValueKind.Array || key.GetArrayLength() != 2 || key[0].ValueKind != JsonValueKind.Number) continue;
            if (key[1].ValueKind == JsonValueKind.Number) result.Add((key[0].GetSingle(), new Vector3(key[1].GetSingle())));
            else if (key[1].ValueKind == JsonValueKind.Array && key[1].GetArrayLength() == 3 && key[1].EnumerateArray().All(n => n.ValueKind == JsonValueKind.Number))
                result.Add((key[0].GetSingle(), new Vector3(key[1][0].GetSingle(), key[1][1].GetSingle(), key[1][2].GetSingle())));
        }
        return result.OrderBy(k => k.Item1).ToList();
    }

    private static Vector3 At(List<(float Time, Vector3 Value)> keys, float time, bool smooth)
    {
        if (time <= keys[0].Time) return keys[0].Value;
        for (int i = 1; i < keys.Count; i++)
        {
            if (time > keys[i].Time) continue;
            float span = keys[i].Time - keys[i - 1].Time, t = span > 1e-6f ? (time - keys[i - 1].Time) / span : 1;
            return Vector3.Lerp(keys[i - 1].Value, keys[i].Value, smooth ? t * t * (3 - 2 * t) : t);
        }
        return keys[^1].Value;
    }
}
