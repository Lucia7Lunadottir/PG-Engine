using System.Numerics;

namespace PG.Core.Timeline;

/// <summary>Что дорожка даёт в эту секунду. Чистая математика: ни движка, ни сцены — поэтому её легко проверять.</summary>
public static class TimelineMath
{
    /// <summary>Куски, которые звучат или играют сейчас, с весом от 0 до 1. Где соседи перекрываются, один плавно уходит, другой приходит: вместе — 1.</summary>
    public static void Active<T>(IReadOnlyList<T> items, float time, List<(T Item, float Weight)> into) where T : TimelineItem
    {
        into.Clear();
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (time < item.Start || time >= item.End) continue;
            float weight = Weight(items, i, time);
            if (weight > 0) into.Add((item, weight));
        }
    }

    public static float Weight<T>(IReadOnlyList<T> items, int i, float time) where T : TimelineItem
    {
        var item = items[i];
        float blendIn = item.BlendIn, blendOut = item.BlendOut, weight = 1;
        if (i > 0 && items[i - 1].End > item.Start)
            blendIn = Math.Max(blendIn, Math.Min(items[i - 1].End, item.End) - item.Start);
        if (i + 1 < items.Count && items[i + 1].Start < item.End)
            blendOut = Math.Max(blendOut, item.End - Math.Max(items[i + 1].Start, item.Start));
        if (blendIn > 0 && time < item.Start + blendIn) weight *= Blend(item.BlendInCurve, (time - item.Start) / blendIn);
        if (blendOut > 0 && time > item.End - blendOut) weight *= Blend(item.BlendOutCurve, (item.End - time) / blendOut);
        return weight;
    }

    /// <summary>Кривая перехода «без своей»: так её зовут в файле и в «Свойствах» клипа.</summary>
    public const string AutoCurve = "Auto";

    /// <summary>Вес клипа на доле x его перехода (0 — край клипа, 1 — переход кончился) по кривой curve. Всегда от 0 до 1.</summary>
    public static float Blend(string curve, float x) =>
        curve.Length == 0 || curve == AutoCurve ? Smooth(x) : Math.Clamp(Easing.Apply(curve, x), 0, 1);

    /// <summary>Кривые перехода таблицей — редактору, чтобы рисовать их на клипах: имя → значения в samples + 1 точках от 0 до 1.</summary>
    public static Dictionary<string, float[]> BlendCurves(int samples = 32)
    {
        var all = new Dictionary<string, float[]>();
        foreach (var name in Easing.Names.Prepend(AutoCurve))
            all[name] = [.. Enumerable.Range(0, samples + 1).Select(n => MathF.Round(Blend(name, (float)n / samples), 4))];
        return all;
    }

    /// <summary>s(x) + s(1 - x) = 1: на перекрытии веса уходящего и приходящего в сумме всегда единица.</summary>
    private static float Smooth(float x)
    {
        x = Math.Clamp(x, 0, 1);
        return x * x * (3 - 2 * x);
    }

    /// <summary>Значение ключей в эту секунду. До первого ключа — первый, после последнего — последний.</summary>
    public static Vector3 Sample(IReadOnlyList<Key> keys, float time)
    {
        if (keys.Count == 0) return Vector3.Zero;
        if (time <= keys[0].Time) return keys[0].Value;
        if (time >= keys[^1].Time) return keys[^1].Value;
        int i = 0;
        while (keys[i + 1].Time < time) i++;
        var (a, b) = (keys[i], keys[i + 1]);
        float span = Math.Max(1e-6f, b.Time - a.Time), t = (time - a.Time) / span;
        return a.Ease switch
        {
            "Step" => a.Value,
            "Linear" => Vector3.Lerp(a.Value, b.Value, t),
            "Smooth" => Hermite(keys, i, t, span),
            _ => Vector3.Lerp(a.Value, b.Value, Easing.Apply(a.Ease, t)),
        };
    }

    /// <summary>Плавная кривая через соседей (Catmull-Rom): без рывков на ключах.</summary>
    private static Vector3 Hermite(IReadOnlyList<Key> keys, int i, float t, float span)
    {
        var (a, b) = (keys[i], keys[i + 1]);
        Vector3 Slope(int k) => k <= 0 || k >= keys.Count - 1 ? Vector3.Zero : (keys[k + 1].Value - keys[k - 1].Value) / Math.Max(1e-6f, keys[k + 1].Time - keys[k - 1].Time);
        Vector3 m0 = Slope(i) * span, m1 = Slope(i + 1) * span;
        float t2 = t * t, t3 = t2 * t;
        return (2 * t3 - 3 * t2 + 1) * a.Value + (t3 - 2 * t2 + t) * m0 + (-2 * t3 + 3 * t2) * b.Value + (t3 - t2) * m1;
    }

    /// <summary>Сигналы между прошлым и нынешним кадром: from &lt; Time ≤ to. Назад время сигналов не даёт.</summary>
    public static IEnumerable<Signal> Crossed(IReadOnlyList<Signal> signals, float from, float to) =>
        to < from ? [] : signals.Where(s => s.Time > from && s.Time <= to || from == 0 && to == 0 && s.Time == 0);

    /// <summary>Где мы внутри клипа анимации, в секундах клипа.</summary>
    public static float LocalTime(AnimationItem item, float time, float clipLength)
    {
        float local = item.Offset + (time - item.Start) * item.Speed;
        if (clipLength <= 0) return Math.Max(0, local);
        if (item.Loop) return ((local % clipLength) + clipLength) % clipLength;
        return Math.Clamp(local, 0, clipLength);
    }

    /// <summary>Сколько пути пройдено, с учётом кривой.</summary>
    public static float Progress(TweenItem item, float time) => Easing.Apply(item.Ease, (time - item.Start) / item.Length);

    /// <summary>Громкость звука: его Volume с плавным появлением и уходом (и на перекрытии с соседом).</summary>
    public static float Volume(IReadOnlyList<AudioItem> items, int i, float time) => items[i].Volume * Weight(items, i, time);
}
