using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PG.Editor.Core;

/// <summary>
/// Цвет света по температуре для полосы под ползунком (перенос с editor core/kelvin.py; та же формула, что в движке
/// PG.Core/LightPhysics.Temperature, но в двойной точности — как у Python, цвет на экране тот же до единицы).
/// </summary>
public static class Kelvin
{
    public static double[] Linear(double kelvin)
    {
        double t = Math.Min(Math.Max(kelvin, 1000), 40000);
        double u = (0.860117757 + 1.54118254e-4 * t + 1.28641212e-7 * t * t) / (1 + 8.42420235e-4 * t + 7.08145163e-7 * t * t);
        double v = (0.317398726 + 4.22806245e-5 * t + 4.20481691e-8 * t * t) / (1 - 2.89741816e-5 * t + 1.61456053e-7 * t * t);
        double x = 3 * u / (2 * u - 8 * v + 4), y = 2 * v / (2 * u - 8 * v + 4);
        double bigX = x / y, bigZ = (1 - x - y) / y;
        double[] rgb = [3.2404542 * bigX - 1.5371385 - 0.4985314 * bigZ, -0.9692660 * bigX + 1.8760108 + 0.0415560 * bigZ, 0.0556434 * bigX - 0.2040259 + 1.0572252 * bigZ];
        rgb = [.. rgb.Select(c => Math.Max(c, 0))];
        double top = Math.Max(rgb.Max(), 1e-6);
        return [.. rgb.Select(c => c / top)];
    }

    private static double Srgb(double c) => c <= 0.0031308 ? 12.92 * c : 1.055 * Math.Pow(c, 1 / 2.4) - 0.055;

    /// <summary>«#ffb46b» — как этот свет выглядит на экране.</summary>
    public static string HexColor(double kelvin) =>
        "#" + string.Concat(Linear(kelvin).Select(c => ((int)Math.Round(Math.Min(Math.Max(Srgb(c), 0), 1) * 255, MidpointRounding.ToEven)).ToString("x2", CultureInfo.InvariantCulture)));
}

/// <summary>
/// Как что-то меняется за жизнь: кривая [[время, значение]] и цвет [[время, "#rrggbb", прозрачность]], время от 0 до 1
/// (перенос с editor core/ramps.py; движок считает так же — PG.Particles/Ramps.cs). Правки возвращают (ключи, номер выбранного).
/// </summary>
public static partial class Ramps
{
    private static bool IsNumber(JsonNode? n) => n is JsonValue v && v.GetValueKind() == System.Text.Json.JsonValueKind.Number;

    private static double N(JsonNode? n) => Section.Number(n)!.Value;

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex Hex();

    /// <summary>Кривая без испорченных точек, по порядку; пусто — прямая.</summary>
    public static List<(double Time, double Value)> Clean(JsonNode? value)
    {
        var keys = (value as JsonArray ?? []).OfType<JsonArray>().Where(k => k.Count == 2 && k.All(IsNumber))
            .Select(k => (Math.Min(1, Math.Max(0, N(k[0]))), N(k[1]))).OrderBy(k => k.Item1).ToList();
        return keys.Count > 0 ? keys : [(0.0, 1.0)];
    }

    public static List<(double Time, string Color, double Opacity)> CleanColors(JsonNode? value)
    {
        var keys = (value as JsonArray ?? []).OfType<JsonArray>()
            .Where(k => k.Count == 3 && IsNumber(k[0]) && IsNumber(k[2]) && Records.Text(k[1]) is { } c && Hex().IsMatch(c))
            .Select(k => (Math.Min(1, Math.Max(0, N(k[0]))), (string)k[1]!, Math.Min(1, Math.Max(0, N(k[2]))))).OrderBy(k => k.Item1).ToList();
        return keys.Count > 0 ? keys : [(0.0, "#ffffff", 1.0)];
    }

    private static double Slope(IReadOnlyList<(double Time, double Value)> keys, int n)
    {
        double Between(int i)
        {
            double span = keys[i + 1].Time - keys[i].Time;
            return span > 1e-6 ? (keys[i + 1].Value - keys[i].Value) / span : 0;
        }
        if (keys.Count < 2) return 0;
        if (n == 0 || n == keys.Count - 1) return Between(Math.Max(0, n - 1));
        double before = Between(n - 1), after = Between(n), most = 3 * Math.Min(Math.Abs(before), Math.Abs(after));
        return before * after <= 0 ? 0 : Math.Max(-most, Math.Min(most, (before + after) / 2));
    }

    public static double At(IReadOnlyList<(double Time, double Value)> keys, double time)
    {
        if (time <= keys[0].Time) return keys[0].Value;
        for (int n = 1; n < keys.Count; n++)
        {
            var ((a, va), (b, vb)) = (keys[n - 1], keys[n]);
            if (time > b) continue;
            if (b - a < 1e-6) return vb;
            double t = (time - a) / (b - a);
            return va * (2 * Math.Pow(t, 3) - 3 * t * t + 1) + Slope(keys, n - 1) * (b - a) * (Math.Pow(t, 3) - 2 * t * t + t)
                + vb * (3 * t * t - 2 * Math.Pow(t, 3)) + Slope(keys, n) * (b - a) * (Math.Pow(t, 3) - t * t);
        }
        return keys[^1].Value;
    }

    /// <summary>(цвет, прозрачность) в этот момент: для нового ключа.</summary>
    public static (string Color, double Opacity) ColorAt(IReadOnlyList<(double Time, string Color, double Opacity)> keys, double time)
    {
        if (time <= keys[0].Time) return (keys[0].Color, keys[0].Opacity);
        for (int n = 0; n < keys.Count - 1; n++)
        {
            var ((a, ca, oa), (b, cb, ob)) = (keys[n], keys[n + 1]);
            if (time > b) continue;
            double t = b > a ? (time - a) / (b - a) : 1;
            int Part(string c, int i) => int.Parse(c.AsSpan(i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            var rgb = new[] { 1, 3, 5 }.Select(i => (int)Math.Round(Part(ca, i) * (1 - t) + Part(cb, i) * t, MidpointRounding.ToEven));
            return ("#" + string.Concat(rgb.Select(v => v.ToString("x2", CultureInfo.InvariantCulture))), oa + (ob - oa) * t);
        }
        return (keys[^1].Color, keys[^1].Opacity);
    }

    // --- правки: каждая возвращает (новые ключи, номер выбранного) -----------------------------------
    public static (List<JsonArray> Keys, int Chosen) Put(IReadOnlyList<JsonArray> keys, JsonArray key)
    {
        var result = keys.Append(key).OrderBy(k => N(k[0])).ToList();
        return (result, result.IndexOf(key));
    }

    /// <summary>Ключ едет между соседями и не перепрыгивает их.</summary>
    public static (List<JsonArray> Keys, int Chosen) Move(IReadOnlyList<JsonArray> keys, int n, double time, double? value = null)
    {
        double low = n > 0 ? N(keys[n - 1][0]) : 0, high = n + 1 < keys.Count ? N(keys[n + 1][0]) : 1;
        var key = new JsonArray([JsonValue.Create(Math.Round(Math.Min(high, Math.Max(low, time)), 4, MidpointRounding.ToEven)), .. keys[n].Skip(1).Select(x => x?.DeepClone())]);
        if (value is { } v) key[1] = Math.Round(v, 4, MidpointRounding.ToEven);
        var result = keys.ToList();
        result[n] = key;
        return (result, n);
    }

    /// <summary>Последний ключ остаётся.</summary>
    public static (List<JsonArray> Keys, int Chosen) Remove(IReadOnlyList<JsonArray> keys, int n) =>
        keys.Count < 2 ? (keys.ToList(), n) : ([.. keys.Where((_, i) => i != n)], Math.Max(0, n - 1));
}
