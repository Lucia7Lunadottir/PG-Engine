using System.Globalization;
using System.Numerics;

namespace PG.Core.Animation;

/// <summary>
/// Читает анимации Unity: файлы .anim, сохранённые текстом. Humanoid-клипы (мышцы вместо костей) — через <see cref="HumanoidClip"/>.
/// </summary>
public static class UnityClip
{
    private const string ShapePrefix = "blendShape.";

    internal const string Rotations = "m_RotationCurves", Eulers = "m_EulerCurves", Positions = "m_PositionCurves", Scales = "m_ScaleCurves", Floats = "m_FloatCurves";
    /// <summary>Углы, как их ставили в Unity (по одной оси на кривую): играет Unity кватернионы, а это — для правки (<see cref="UnityClipToPg"/>).</summary>
    internal const string EditorEulers = "m_EulerEditorCurves";

    internal struct Key { public float Time; public float[] Value, In, Out; }

    internal sealed class Curve { public string Section = "", Path = "", Attribute = ""; public int Order = 4; public List<Key> Keys = []; }

    /// <summary>Мышца или место тела Humanoid-клипа: кривая без пути в m_FloatCurves.</summary>
    internal static bool IsHuman(Curve c) => c.Section == Floats && c.Path.Length == 0 && HumanoidClip.IsHumanCurve(c.Attribute);

    internal static bool IsShape(Curve c) => c.Attribute.StartsWith(ShapePrefix, StringComparison.Ordinal);

    internal static string ShapeName(Curve c) => c.Attribute[ShapePrefix.Length..];

    /// <summary>Длина клипа: m_StopTime, а без него — по последнему ключу.</summary>
    internal static float LengthOf(List<Curve> curves, float stop) =>
        stop > 0 ? stop : Math.Max(1f / Clip.Rate, curves.Count == 0 ? 0 : curves.Max(c => c.Keys.Count == 0 ? 0 : c.Keys[^1].Time));

    public static Clip Read(string name, IEnumerable<string> lines)
    {
        var events = new List<(float Time, string Name)>();
        var (curves, length, loop, others) = Parse(lines, events);
        curves.RemoveAll(c => c.Section == EditorEulers);          // их играет не Unity, а только её редактор
        if (curves.Any(IsHuman))
            return HumanoidClip.Make(name, [.. curves.Where(IsHuman)], length, loop, Parts(events, length));
        if (curves.Count == 0 && others) return new Clip(name, Math.Max(length, 1f / Clip.Rate), loop, []) { FromUnity = true, Events = Parts(events, length) };       // двигает только материалы
        if (curves.Count == 0)
            throw new InvalidDataException("no bone curves (a Humanoid clip or not a Unity text .anim)");
        length = LengthOf(curves, length);
        var shapes = curves.Where(c => c.Attribute.StartsWith(ShapePrefix, StringComparison.Ordinal) && c.Keys.Count > 0)
            .GroupBy(c => c.Attribute[ShapePrefix.Length..]).ToDictionary(g => g.Key, g => Sample(g, length, "m_FloatCurves", (_, v) => v[0] / 100f)!);
        var tracks = curves.Where(c => c.Keys.Count > 0 && c.Section is not (Floats or EditorEulers)).GroupBy(c => c.Path).Select(group => new ClipTrack(group.Key)
        {
            Rotations = Sample(group, length, "m_RotationCurves", (_, v) => Turn(new Quaternion(v[0], v[1], v[2], v[3])))
                     ?? Sample(group, length, "m_EulerCurves", (c, v) => Turn(Euler(v, c.Order))),
            Positions = Sample(group, length, "m_PositionCurves", (_, v) => new Vector3(-v[0], v[1], v[2])),
            Scales = Sample(group, length, UnityClip.Scales, (_, v) => new Vector3(v[0], v[1], v[2])),
        }).ToList();
        return new Clip(name, length, loop, tracks) { FromUnity = true, Shapes = shapes, Events = Parts(events, length) };
    }

    internal static List<ClipEvent> Parts(List<(float Time, string Name)> events, float length) =>
        events.Where(e => e.Name.Length > 0).Select(e => new ClipEvent(length > 0 ? Math.Clamp(e.Time / length, 0, 1) : 0, e.Name)).ToList();


    /// <summary>Unity зеркальна по X.</summary>
    internal static Quaternion Turn(Quaternion q) => Quaternion.Normalize(new Quaternion(q.X, -q.Y, -q.Z, q.W));

    internal static Quaternion Euler(float[] degrees, int order)
    {
        const float Radians = MathF.PI / 180f;
        var x = Quaternion.CreateFromAxisAngle(Vector3.UnitX, degrees[0] * Radians);
        var y = Quaternion.CreateFromAxisAngle(Vector3.UnitY, degrees[1] * Radians);
        var z = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, degrees[2] * Radians);
        // порядок Unity: XYZ, XZY, YZX, YXZ, ZXY (обычный), ZYX — что поворачивает первым, то справа
        return order switch { 0 => z * y * x, 1 => y * z * x, 2 => x * z * y, 3 => z * x * y, 5 => x * y * z, _ => y * x * z };
    }

    internal static T[]? Sample<T>(IEnumerable<Curve> curves, float length, string section, Func<Curve, float[], T> make)
    {
        if (curves.FirstOrDefault(c => c.Section == section) is not { } curve) return null;
        return Enumerable.Range(0, Clip.FramesIn(length)).Select(i => make(curve, At(curve.Keys, Clip.TimeOf(i, length)))).ToArray();
    }

    private static float[] At(List<Key> keys, float time)
    {
        if (time <= keys[0].Time) return keys[0].Value;
        for (int i = 1; i < keys.Count; i++)
        {
            if (time > keys[i].Time) continue;
            Key a = keys[i - 1], b = keys[i];
            float span = b.Time - a.Time, t = span > 1e-6f ? (time - a.Time) / span : 1f;
            var result = new float[a.Value.Length];
            for (int n = 0; n < result.Length; n++)
                result[n] = Hermite(a.Value[n], a.Out[n] * span, b.Value[n], b.In[n] * span, t);
            return result;
        }
        return keys[^1].Value;
    }

    private static float Hermite(float a, float outSlope, float b, float inSlope, float t)
    {
        if (!float.IsFinite(outSlope) || !float.IsFinite(inSlope)) return t < 1 ? a : b;      // ступенька
        float t2 = t * t, t3 = t2 * t;
        return (2 * t3 - 3 * t2 + 1) * a + (t3 - 2 * t2 + t) * outSlope + (3 * t2 - 2 * t3) * b + (t3 - t2) * inSlope;
    }

    internal static (List<Curve> Curves, float Length, bool Loop, bool Others) Parse(IEnumerable<string> lines, List<(float Time, string Name)> events)
    {
        var curves = new List<Curve>();
        string section = "";
        Curve? curve = null;
        float length = 0;
        bool loop = false, path = false;
        foreach (var line in lines)
        {
            var text = line.Trim();
            // длинный путь Unity переносит на следующую строку
            if (path && !text.Contains(": ", StringComparison.Ordinal) && !text.StartsWith('-') && !text.EndsWith(':')) { curve!.Path += " " + text; continue; }
            path = false;
            if (line.StartsWith("  m_", StringComparison.Ordinal))
            {
                section = text[..text.IndexOf(':')];
                curve = null;
            }
            if (text.StartsWith("m_StopTime:", StringComparison.Ordinal)) length = Number(text);
            else if (text.StartsWith("m_LoopTime:", StringComparison.Ordinal)) loop = Number(text) > 0;
            if (section == "m_Events" && text.StartsWith("- time:", StringComparison.Ordinal))
                events.Add((Number(text), ""));
            else if (section == "m_Events" && events.Count > 0 && text.StartsWith("functionName:", StringComparison.Ordinal))
                events[^1] = (events[^1].Time, text[13..].Trim());
            if (section is not (Rotations or Eulers or Positions or Scales or Floats or EditorEulers))
                continue;
            if (text is "- curve:" or "curve:") curves.Add(curve = new Curve { Section = section });
            else if (curve is not null) path = ReadLine(curve, text);
        }
        foreach (var c in curves) c.Path = c.Path.Trim('\'', '"');
        int all = curves.Count;
        curves.RemoveAll(c => c.Section == "m_FloatCurves" && !c.Attribute.StartsWith(ShapePrefix, StringComparison.Ordinal) && !IsHuman(c));
        return (curves, length, loop, all > 0);
    }

    /// <summary>true, если строка — путь к кости: у него бывает продолжение.</summary>
    private static bool ReadLine(Curve curve, string text)
    {
        text = text.TrimStart('-', ' ');
        int last = curve.Keys.Count - 1;
        if (last < 0 && (text.StartsWith("value:", StringComparison.Ordinal) || text.Contains("Slope:", StringComparison.Ordinal)))
            return false;
        if (text.StartsWith("time:", StringComparison.Ordinal))
            curve.Keys.Add(new Key { Time = Number(text), Value = [], In = [], Out = [] });
        else if (text.StartsWith("value:", StringComparison.Ordinal))
            curve.Keys[last] = curve.Keys[last] with { Value = Numbers(text) };
        else if (text.StartsWith("inSlope:", StringComparison.Ordinal))
            curve.Keys[last] = curve.Keys[last] with { In = Numbers(text) };
        else if (text.StartsWith("outSlope:", StringComparison.Ordinal))
            curve.Keys[last] = curve.Keys[last] with { Out = Numbers(text) };
        else if (text.StartsWith("m_RotationOrder:", StringComparison.Ordinal))
            curve.Order = (int)Number(text);
        else if (text.StartsWith("attribute:", StringComparison.Ordinal)) curve.Attribute = text[10..].Trim().Trim('\'', '"');
        else if (text.StartsWith("path:", StringComparison.Ordinal))
        {
            curve.Path = text[5..].Trim();
            return true;
        }
        return false;
    }

    private static float Number(string text) => Parse(text[(text.IndexOf(':') + 1)..]);

    /// <summary>value: {x: 1, y: 2, z: 3}</summary>
    private static float[] Numbers(string text) =>
        !text.Contains('{') ? [Number(text)] : text[(text.IndexOf('{') + 1)..].TrimEnd('}').Split(',').Select(part => Parse(part[(part.IndexOf(':') + 1)..])).ToArray();

    private static float Parse(string text) => text.Trim() switch
    {
        "Infinity" or "inf" => float.PositiveInfinity,
        "-Infinity" or "-inf" => float.NegativeInfinity,
        var number => float.Parse(number, CultureInfo.InvariantCulture),
    };
}
