using System.Text.Json;

namespace PG.Editor.Animation;

/// <summary>
/// Ключ дорожки клипа: время, значение и вид кривой после него.
/// Значение — число, несколько чисел (место, поворот, цвет) или текст (выбор из списка, файл: меняется ступенькой).
/// </summary>
/// <param name="Time">Секунда клипа.</param>
/// <param name="Values">Составляющие значения; у текста — один ноль (на графике такие ключи лежат в одну линию).</param>
/// <param name="Many">Значение — список чисел, а не одно число.</param>
/// <param name="Raw">Значение как в файле клипа: чтобы вернуть его редактору без потерь.</param>
/// <param name="Mode">"" — обычный, auto, linear, step или free (свои наклоны In и Out).</param>
/// <param name="In">Свой наклон на входе в ключ, по числу на составляющую (только у free).</param>
/// <param name="Out">Свой наклон на выходе из ключа (только у free).</param>
/// <param name="Step">У ключа со своими наклонами стоит ещё и «ступенька».</param>
public sealed record CurveKey(double Time, double[] Values, bool Many, JsonElement Raw, string Mode, double[]? In = null, double[]? Out = null, bool Step = false)
{
    /// <summary>Значение — текст: плавно меняться не может.</summary>
    public bool Text => Raw.ValueKind == JsonValueKind.String;

    /// <summary>У ключа свои ручки наклона (вид «свободно»).</summary>
    public bool Free => Mode == "free";

    /// <summary>Прочитать ключ, как он лежит в клипе: [время, значение] или [время, значение, вид].</summary>
    public static CurveKey Read(JsonElement key)
    {
        var value = key[1];
        var mode = key.GetArrayLength() > 2 ? key[2] : default;
        if (mode.ValueKind != JsonValueKind.Object)
            return new CurveKey(key[0].GetDouble(), Parts(value), value.ValueKind == JsonValueKind.Array, value.Clone(), mode.ValueKind == JsonValueKind.String ? mode.GetString() ?? "" : "");
        bool step = mode.TryGetProperty("step", out var s) && s.ValueKind == JsonValueKind.True;
        return new CurveKey(key[0].GetDouble(), Parts(value), value.ValueKind == JsonValueKind.Array, value.Clone(), "free", Parts(mode.GetProperty("in")), Parts(mode.GetProperty("out")), step);
    }

    /// <summary>Составляющие значения: список — как есть, число — одно, текст — ноль.</summary>
    public static double[] Parts(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Array => [.. value.EnumerateArray().Select(Number)],
        JsonValueKind.String => [0.0],
        _ => [Number(value)],
    };

    private static double Number(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.Number => v.GetDouble(),
        JsonValueKind.True => 1,
        _ => 0,
    };
}

/// <summary>
/// Математика кривых клипа — та же, что в игре и в редакторе (editor/pg_editor/core/anim/anim_clip.py): наклоны в ключе
/// и значение между двумя ключами. Нужна окну «Анимация», чтобы нарисовать кривую и ручки.
/// </summary>
public static class ClipCurves
{
    /// <summary>Круче трёх соседних наклонов нельзя: кривая перелетит за ключ.</summary>
    private static double Gentle(double before, double after, double through)
    {
        if (before * after <= 0) return 0;
        double most = 3 * Math.Min(Math.Abs(before), Math.Abs(after));
        return Math.Clamp(through, -most, most);
    }

    /// <summary>Наклон сам собой: плавно через соседей, но на вершине не перелетает.</summary>
    private static double[] Auto(IReadOnlyList<CurveKey> keys, int n)
    {
        var flat = new double[keys[n].Values.Length];
        if (n == 0 || n == keys.Count - 1) return flat;
        var (a, b, c) = (keys[n - 1], keys[n], keys[n + 1]);
        if (a.Text || b.Text || c.Text) return flat;
        if (b.Time - a.Time < 1e-6 || c.Time - b.Time < 1e-6) return flat;
        int count = Math.Min(a.Values.Length, Math.Min(b.Values.Length, c.Values.Length));
        var slopes = new double[count];
        for (int p = 0; p < count; p++)
        {
            double before = (b.Values[p] - a.Values[p]) / (b.Time - a.Time);
            double after = (c.Values[p] - b.Values[p]) / (c.Time - b.Time);
            double through = (c.Values[p] - a.Values[p]) / (c.Time - a.Time);
            slopes[p] = Gentle(before, after, through);
        }
        return slopes;
    }

    /// <summary>(вход, выход) кривой в ключе n — по числу на каждую составляющую.</summary>
    public static (double[] In, double[] Out) Slopes(IReadOnlyList<CurveKey> keys, int n)
    {
        var key = keys[n];
        if (key.Mode == "auto")
        {
            var auto = Auto(keys, n);
            return (auto, auto);
        }
        if (key.Free) return (key.In!, key.Out!);
        var flat = new double[key.Values.Length];
        return (flat, flat);
    }

    /// <summary>Значение (по составляющим) между ключами n и n + 1 в момент time. smooth — настройка клипа «плавно».</summary>
    public static double[] Curve(IReadOnlyList<CurveKey> keys, int n, double time, bool smooth = true)
    {
        var (a, b) = (keys[n], keys[n + 1]);
        double t = b.Time > a.Time ? (time - a.Time) / (b.Time - a.Time) : 1.0;
        if (a.Mode == "step" || a.Step || a.Text || b.Text) return t >= 1 ? b.Values : a.Values;
        int count = Math.Min(a.Values.Length, b.Values.Length);
        var mixed = new double[count];
        if (a.Mode == "linear" || (a.Mode.Length == 0 && !smooth))
        {
            for (int p = 0; p < count; p++) mixed[p] = a.Values[p] + (b.Values[p] - a.Values[p]) * t;
            return mixed;
        }
        double span = b.Time - a.Time;
        var way = Slopes(keys, n).Out;
        var back = Slopes(keys, n + 1).In;
        count = Math.Min(count, Math.Min(way.Length, back.Length));
        mixed = new double[count];
        double t2 = t * t;
        double t3 = t2 * t;
        for (int p = 0; p < count; p++)
        {
            double fromStart = a.Values[p] * (2 * t3 - 3 * t2 + 1) + way[p] * span * (t3 - 2 * t2 + t);
            double toEnd = b.Values[p] * (3 * t2 - 2 * t3) + back[p] * span * (t3 - t2);
            mixed[p] = fromStart + toEnd;
        }
        return mixed;
    }
}
