using System.Numerics;

namespace PG.Core.Animation;

/// <summary>
/// Углы кости, как их ставили в редакторе Unity (m_EulerEditorCurves, localEulerAnglesRaw.x/y/z): по кривой на ось, у каждой
/// свои ключи. Играет Unity кватернионы, собранные из этих углов; для правки же нужны сами углы — те ключи, что ставила она.
/// Здесь три кривые становятся одной дорожкой из трёх чисел: ключ — в каждый момент, где он есть хоть у одной оси. У оси без
/// ключа в этот момент берутся её значение и наклон там же — кубическая кривая, разрезанная в точке с тем же наклоном,
/// остаётся той же кривой, поэтому дорожка рисует то же, что три кривые.
/// </summary>
internal static class UnityEulerKeys
{
    private const float Same = 1e-5f;

    public readonly record struct Key(float Time, Vector3 Value, Vector3 In, Vector3 Out, bool Step);

    /// <summary>Кривые углов кости по путям: x, y, z. Берутся Raw (как поставлены), иначе обычные; кривые с NaN не годятся.</summary>
    public static Dictionary<string, UnityClip.Curve[]> Find(List<UnityClip.Curve> curves)
    {
        var result = new Dictionary<string, UnityClip.Curve[]>();
        foreach (var prefix in new[] { "localEulerAnglesRaw.", "localEulerAngles." })
            foreach (var group in curves.Where(c => c.Section == UnityClip.EditorEulers && c.Attribute.StartsWith(prefix, StringComparison.Ordinal)).GroupBy(c => c.Path))
            {
                if (result.ContainsKey(group.Key)) continue;
                var axes = "xyz".Select(a => group.FirstOrDefault(c => c.Attribute == prefix + a)).ToArray();
                if (axes.All(c => c is { Keys.Count: > 0 } && c.Keys.All(k => !float.IsNaN(k.Value[0]) && !float.IsNaN(k.In[0]) && !float.IsNaN(k.Out[0]))))
                    result[group.Key] = axes!;
            }
        return result;
    }

    /// <summary>
    /// Годятся ли углы: дают ли они ту же позу, что кватернионы, которые Unity играет, — в каждом кадре не дальше полградуса.
    /// В её клипах бывают устаревшие или «перескакивающие» через 180° углы (проверено 10.12: до 180° мимо) — тогда кадры.
    /// </summary>
    public static bool Agree(List<Key> keys, Quaternion[] played, float length)
    {
        for (int i = 0; i < played.Length; i++)
        {
            var d = Value(keys, Clip.TimeOf(i, length)) * (MathF.PI / 180);
            var q = UnityClip.Turn(Quaternion.CreateFromYawPitchRoll(d.Y, d.X, d.Z));         // углы Unity (Z, X, Y) и её зеркало
            if (MathF.Abs(Quaternion.Dot(Quaternion.Normalize(q), Quaternion.Normalize(played[i]))) < MathF.Cos(.25f * MathF.PI / 180))
                return false;
        }
        return true;
    }

    /// <summary>Значение дорожки в момент t (Unity-углы, без зеркала) — та же кривая Эрмита, что у движка.</summary>
    private static Vector3 Value(List<Key> keys, float t)
    {
        if (t <= keys[0].Time) return keys[0].Value;
        for (int i = 1; i < keys.Count; i++)
        {
            if (t > keys[i].Time) continue;
            var (a, b) = (keys[i - 1], keys[i]);
            float span = b.Time - a.Time, u = span > 1e-6f ? (t - a.Time) / span : 1;
            if (a.Step) return u >= 1 ? b.Value : a.Value;
            float u2 = u * u, u3 = u2 * u;
            return a.Value * (2 * u3 - 3 * u2 + 1) + a.Out * (span * (u3 - 2 * u2 + u)) + b.Value * (3 * u2 - 2 * u3) + b.In * (span * (u3 - u2));
        }
        return keys[^1].Value;
    }

    public static List<Key> Merge(UnityClip.Curve[] axes)
    {
        var times = axes.SelectMany(c => c.Keys.Select(k => k.Time)).Order().ToList();
        var unique = new List<float>();
        foreach (var t in times)
            if (unique.Count == 0 || t - unique[^1] > Same) unique.Add(t);
        var result = new List<Key>();
        foreach (var t in unique)
        {
            var parts = axes.Select(c => At(c.Keys, t)).ToArray();
            result.Add(new Key(t, new(parts[0].Value, parts[1].Value, parts[2].Value), new(parts[0].In, parts[1].In, parts[2].In),
                new(parts[0].Out, parts[1].Out, parts[2].Out), parts.Any(p => p.Step)));
        }
        return result;
    }

    /// <summary>Значение одной оси в момент t, наклоны входа и выхода и ступенька ли кусок, который отсюда начинается.</summary>
    private static (float Value, float In, float Out, bool Step) At(List<UnityClip.Key> keys, float t)
    {
        if (t <= keys[0].Time + Same)
            return t < keys[0].Time - Same ? (keys[0].Value[0], 0, 0, false) : Own(keys, 0);
        for (int i = 1; i < keys.Count; i++)
        {
            if (Math.Abs(keys[i].Time - t) <= Same) return Own(keys, i);
            if (keys[i].Time < t) continue;
            var (a, b) = (keys[i - 1], keys[i]);
            float span = b.Time - a.Time, u = (t - a.Time) / span;
            if (!float.IsFinite(a.Out[0]) || !float.IsFinite(b.In[0])) return (a.Value[0], 0, 0, true);
            float u2 = u * u, u3 = u2 * u;
            float value = (2 * u3 - 3 * u2 + 1) * a.Value[0] + (u3 - 2 * u2 + u) * span * a.Out[0] + (3 * u2 - 2 * u3) * b.Value[0] + (u3 - u2) * span * b.In[0];
            float slope = ((6 * u2 - 6 * u) * a.Value[0] + (3 * u2 - 4 * u + 1) * span * a.Out[0] + (6 * u - 6 * u2) * b.Value[0] + (3 * u2 - 2 * u) * span * b.In[0]) / span;
            return (value, slope, slope, false);
        }
        return (keys[^1].Value[0], 0, 0, false);
    }

    private static (float, float, float, bool) Own(List<UnityClip.Key> keys, int i)
    {
        var k = keys[i];
        bool step = i + 1 < keys.Count && (!float.IsFinite(k.Out[0]) || !float.IsFinite(keys[i + 1].In[0]));
        // до первого ключа и после последнего ось стоит: наклон там — ноль, даже если в ключе записан другой
        float back = i == 0 || !float.IsFinite(k.In[0]) ? 0 : k.In[0], way = i == keys.Count - 1 || !float.IsFinite(k.Out[0]) ? 0 : k.Out[0];
        return (k.Value[0], back, way, step);
    }
}
