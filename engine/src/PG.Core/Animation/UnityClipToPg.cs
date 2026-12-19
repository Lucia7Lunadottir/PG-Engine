using System.Numerics;
using System.Text.Json.Nodes;

namespace PG.Core.Animation;

/// <summary>
/// Клип Unity (.anim) — в наш .pganim, чтобы его можно было править в окне «Анимация» (её 10.12: «читать умеем, а
/// редактировать нет»; совместимость с Unity обратно не нужна). Играет так же, как исходный: ключи и их наклоны переносятся
/// как есть (кривая Эрмита у обоих одна), зеркало Unity по X учтено, а клип помечен "from": "unity" — у такого клипа
/// кости и корень понимаются так же, как у .anim (<see cref="Rig"/>, ClipSkeletons).
/// Дорожки: BoneRotation (градусы, порядок Unity ZXY), BonePosition, BoneScale — на кость по её пути; Shape — мимика; Event.
/// Поворот кватернионами и редкие порядки углов переводятся покадрово (30 кадров в секунду — как движок и так их хранит).
/// Не переносятся кривые материалов и других полей (их и .anim пока не играет).
/// </summary>
public static class UnityClipToPg
{
    public static JsonObject Convert(IEnumerable<string> lines)
    {
        var events = new List<(float Time, string Name)>();
        var (curves, stop, loop, _) = UnityClip.Parse(lines, events);
        if (curves.Any(UnityClip.IsHuman))
            throw new InvalidDataException("a Humanoid clip (muscles) plays as is, but can't be edited yet");
        float length = UnityClip.LengthOf(curves, stop);
        var tracks = new JsonArray();
        var authored = UnityEulerKeys.Find(curves);         // углы, как их ставили в Unity: правятся куда лучше кадров
        foreach (var curve in curves.Where(c => c.Keys.Count > 0))
        {
            var track = curve.Section switch
            {
                UnityClip.Rotations when Authored(authored, curve, length) is { } keys => Merged(curve.Path, keys),
                UnityClip.Eulers when curve.Order == 4 && !Covered(curves, curve) => Keyed("BoneRotation", curve.Path, curve, v => [v[0], -v[1], -v[2]]),
                UnityClip.Eulers when !Covered(curves, curve) => Baked(curve.Path, curve, length, v => UnityClip.Turn(UnityClip.Euler(v, curve.Order))),
                UnityClip.Rotations => Baked(curve.Path, curve, length, v => UnityClip.Turn(new Quaternion(v[0], v[1], v[2], v[3]))),
                UnityClip.Positions => Keyed("BonePosition", curve.Path, curve, v => [-v[0], v[1], v[2]]),
                UnityClip.Scales => Keyed("BoneScale", curve.Path, curve, v => [v[0], v[1], v[2]]),
                UnityClip.Floats when UnityClip.IsShape(curve) => Keyed("Shape", UnityClip.ShapeName(curve), curve, v => [v[0] / 100f]),
                _ => null,
            };
            if (track is not null) tracks.Add(track);
        }
        foreach (var (time, name) in events.Where(e => e.Name.Length > 0))
            tracks.Add(new JsonObject { ["kind"] = "Event", ["target"] = name, ["keys"] = new JsonArray(new JsonArray(time, 0)) });
        return new JsonObject { ["length"] = length, ["loop"] = loop, ["smooth"] = true, ["from"] = "unity", ["tracks"] = tracks };
    }

    /// <summary>Её ключи углов для этой кости, если они дают ту же позу, что играет Unity; иначе null — тогда кадры.</summary>
    private static List<UnityEulerKeys.Key>? Authored(Dictionary<string, UnityClip.Curve[]> authored, UnityClip.Curve curve, float length)
    {
        if (!authored.TryGetValue(curve.Path, out var axes)) return null;
        var keys = UnityEulerKeys.Merge(axes);
        var played = UnityClip.Sample([curve], length, curve.Section, (_, v) => UnityClip.Turn(new Quaternion(v[0], v[1], v[2], v[3])))!;
        return UnityEulerKeys.Agree(keys, played, length) ? keys : null;
    }

    /// <summary>Дорожка из трёх кривых редактора Unity: значения и наклоны тем же зеркалом (y и z — с минусом).</summary>
    private static JsonObject Merged(string target, List<UnityEulerKeys.Key> merged)
    {
        static float[] Flip(Vector3 v) => [v.X, -v.Y, -v.Z];
        var keys = new JsonArray();
        foreach (var k in merged)
        {
            var shape = new JsonObject { ["in"] = Numbers(Flip(k.In)), ["out"] = Numbers(Flip(k.Out)) };
            if (k.Step) shape["step"] = true;
            keys.Add(new JsonArray(k.Time, Numbers(Flip(k.Value)), shape));
        }
        return new JsonObject { ["kind"] = "BoneRotation", ["target"] = target, ["keys"] = keys };
    }

    /// <summary>У кости есть и кватернионы: .anim играет их (<see cref="UnityClip"/>), углы — лишь запись для редактора Unity.</summary>
    private static bool Covered(List<UnityClip.Curve> all, UnityClip.Curve euler) =>
        all.Any(c => c.Section == UnityClip.Rotations && c.Path == euler.Path && c.Keys.Count > 0);

    /// <summary>Ключи как есть: значение и наклоны тем же пересчётом (он линейный, наклоны переводятся так же).</summary>
    private static JsonObject Keyed(string kind, string target, UnityClip.Curve curve, Func<float[], float[]> map)
    {
        var keys = new JsonArray();
        for (int i = 0; i < curve.Keys.Count; i++)
        {
            var key = curve.Keys[i];
            var value = map(Fill(key.Value, curve));
            var (back, way) = (Fill(key.In, curve), Fill(key.Out, curve));
            // бесконечный наклон в Unity — ступенька: до следующего ключа значение не меняется
            bool step = !way.All(float.IsFinite) || i + 1 < curve.Keys.Count && !Fill(curve.Keys[i + 1].In, curve).All(float.IsFinite);
            var shape = new JsonObject { ["in"] = Numbers(map(Finite(back))), ["out"] = Numbers(map(Finite(way))) };
            if (step) shape["step"] = true;
            keys.Add(new JsonArray(key.Time, Numbers(value), shape));
        }
        return new JsonObject { ["kind"] = kind, ["target"] = target, ["keys"] = keys };
    }

    /// <summary>Покадрово: поворот в каждом кадре, в углы по порядку движка (Z, X, Y), без скачков через 360°.</summary>
    private static JsonObject Baked(string target, UnityClip.Curve curve, float length, Func<float[], Quaternion> make)
    {
        var turns = UnityClip.Sample([curve], length, curve.Section, (_, v) => make(v))!;
        var keys = new JsonArray();
        var last = Angles.Of(turns[0]);
        for (int i = 0; i < turns.Length; i++)
        {
            var angles = Angles.Near(Angles.Of(turns[i]), last);
            last = angles;
            keys.Add(new JsonArray(Clip.TimeOf(i, length), Numbers([angles.X, angles.Y, angles.Z]), "linear"));
        }
        return new JsonObject { ["kind"] = "BoneRotation", ["target"] = target, ["keys"] = keys };
    }

    private static float[] Fill(float[] numbers, UnityClip.Curve curve)
    {
        int want = curve.Section switch { UnityClip.Rotations => 4, UnityClip.Floats => 1, _ => 3 };
        return numbers.Length >= want ? numbers : [.. numbers, .. new float[want - numbers.Length]];
    }

    private static float[] Finite(float[] numbers) => [.. numbers.Select(n => float.IsFinite(n) ? n : 0)];

    private static JsonNode Numbers(float[] v) => v.Length == 1 ? JsonValue.Create(v[0]) : new JsonArray([.. v.Select(n => (JsonNode)JsonValue.Create(n))]);
}

/// <summary>Углы поворота в градусах, как их понимает .pganim: сначала Z, потом X, потом Y (CreateFromYawPitchRoll).</summary>
public static class Angles
{
    private const float Degrees = 180f / MathF.PI;

    /// <summary>Углы поворота; из двух записей одного и того же поворота — та, где углы меньше ([43, −180, 180] — это [137, 0, 0]).</summary>
    public static Vector3 Of(Quaternion q)
    {
        var a = Raw(q);
        var b = new Vector3(180 - a.X, a.Y + 180, a.Z + 180);         // тот же поворот, записанный иначе
        static float Size(Vector3 v) => MathF.Abs(Wrap(v.X)) + MathF.Abs(Wrap(v.Y)) + MathF.Abs(Wrap(v.Z));
        var best = Size(b) < Size(a) - 1e-3f ? b : a;
        return new Vector3(Wrap(best.X), Wrap(best.Y), Wrap(best.Z));
    }

    /// <summary>Поворот по углам .pganim (как Turn у <see cref="PgClip"/>).</summary>
    public static Quaternion ToQuaternion(Vector3 degrees)
    {
        var r = degrees * (MathF.PI / 180f);
        return Quaternion.CreateFromYawPitchRoll(r.Y, r.X, r.Z);
    }

    /// <summary>В пределы −180…180.</summary>
    private static float Wrap(float a) => a - 360f * MathF.Round(a / 360f);

    /// <summary>Те же углы, но ближе всего к прошлым: из двух записей поворота и с поправкой на целые круги.</summary>
    public static Vector3 Near(Vector3 v, Vector3 last)
    {
        static float One(float a, float b) => a + 360f * MathF.Round((b - a) / 360f);
        Vector3 Closest(Vector3 x) => new(One(x.X, last.X), One(x.Y, last.Y), One(x.Z, last.Z));
        var (a, b) = (Closest(v), Closest(new Vector3(180 - v.X, v.Y + 180, v.Z + 180)));
        return Vector3.DistanceSquared(b, last) < Vector3.DistanceSquared(a, last) - 1e-3f ? b : a;
    }

    private static Vector3 Raw(Quaternion q)
    {
        q = Quaternion.Normalize(q);
        float pitch = MathF.Asin(Math.Clamp(2 * (q.W * q.X - q.Y * q.Z), -1, 1));
        float yaw = MathF.Atan2(2 * (q.W * q.Y + q.X * q.Z), 1 - 2 * (q.X * q.X + q.Y * q.Y));
        float roll = MathF.Atan2(2 * (q.W * q.Z + q.X * q.Y), 1 - 2 * (q.X * q.X + q.Z * q.Z));
        return new Vector3(pitch, yaw, roll) * Degrees;
    }

}
