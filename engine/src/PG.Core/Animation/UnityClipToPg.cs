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
        float length = UnityClip.LengthOf(curves, stop);
        var tracks = new JsonArray();
        foreach (var curve in curves.Where(c => c.Keys.Count > 0))
        {
            var track = curve.Section switch
            {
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
        var last = Vector3.Zero;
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

    public static Vector3 Of(Quaternion q)
    {
        q = Quaternion.Normalize(q);
        float pitch = MathF.Asin(Math.Clamp(2 * (q.W * q.X - q.Y * q.Z), -1, 1));
        float yaw = MathF.Atan2(2 * (q.W * q.Y + q.X * q.Z), 1 - 2 * (q.X * q.X + q.Y * q.Y));
        float roll = MathF.Atan2(2 * (q.W * q.Z + q.X * q.Y), 1 - 2 * (q.X * q.X + q.Z * q.Z));
        return new Vector3(pitch, yaw, roll) * Degrees;
    }

    /// <summary>Те же углы, но ближе всего к прошлым: 179° → −179° не крутит кость на целый круг.</summary>
    public static Vector3 Near(Vector3 v, Vector3 last)
    {
        static float One(float a, float b) => a + 360f * MathF.Round((b - a) / 360f);
        return new Vector3(One(v.X, last.X), One(v.Y, last.Y), One(v.Z, last.Z));
    }
}
