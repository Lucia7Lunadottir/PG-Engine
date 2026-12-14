using System.Globalization;
using System.Numerics;
using System.Text.Json;

namespace PG.Emitters;

/// <summary>Кривая от 0 до 1: точки [время, значение], между ними плавно и без перелёта.</summary>
public sealed class Ramp
{
    public const int Steps = 64;

    private readonly float[] values = new float[Steps];

    private Ramp(List<(float Time, float Value)> keys)
    {
        for (int i = 0; i < Steps; i++) values[i] = At(keys, i / (Steps - 1f));
    }

    public static Ramp Flat { get; } = new([(0, 1)]);

    /// <summary>Испорченное пропускается; ничего не осталось — единица.</summary>
    public static Ramp Read(JsonElement json)
    {
        var keys = new List<(float, float)>();
        if (json.ValueKind == JsonValueKind.Array)
            foreach (var key in json.EnumerateArray())
                if (key.ValueKind == JsonValueKind.Array && key.GetArrayLength() == 2 && key.EnumerateArray().All(n => n.ValueKind == JsonValueKind.Number))
                    keys.Add((Math.Clamp(key[0].GetSingle(), 0, 1), key[1].GetSingle()));
        return keys.Count > 0 ? new Ramp([.. keys.OrderBy(k => k.Item1)]) : Flat;
    }

    public float At(float part)
    {
        float at = Math.Clamp(part, 0, 1) * (Steps - 1);
        int low = Math.Min((int)at, Steps - 2);
        return values[low] + (values[low + 1] - values[low]) * (at - low);
    }

    /// <summary>Самое большое значение.</summary>
    public float Top => values.Max(MathF.Abs);

    private static float At(List<(float Time, float Value)> keys, float time)
    {
        if (time <= keys[0].Time) return keys[0].Value;
        for (int n = 1; n < keys.Count; n++)
        {
            if (time > keys[n].Time) continue;
            var (a, b) = (keys[n - 1], keys[n]);
            float span = b.Time - a.Time;
            if (span < 1e-6f) return b.Value;
            float t = (time - a.Time) / span, t2 = t * t, t3 = t2 * t;
            return a.Value * (2 * t3 - 3 * t2 + 1) + Slope(keys, n - 1) * span * (t3 - 2 * t2 + t) + b.Value * (3 * t2 - 2 * t3) + Slope(keys, n) * span * (t3 - t2);
        }
        return keys[^1].Value;
    }

    /// <summary>Как «Авто» в окне «Анимация». Крайние точки идут прямо.</summary>
    private static float Slope(List<(float Time, float Value)> keys, int n)
    {
        float Between(int i) => keys[i + 1].Time - keys[i].Time is var span and > 1e-6f ? (keys[i + 1].Value - keys[i].Value) / span : 0;
        if (keys.Count < 2) return 0;
        if (n == 0) return Between(0);
        if (n == keys.Count - 1) return Between(n - 1);
        float before = Between(n - 1), after = Between(n), most = 3 * Math.Min(MathF.Abs(before), MathF.Abs(after));
        return before * after <= 0 ? 0 : Math.Clamp((before + after) / 2, -most, most);
    }
}

/// <summary>Цвет от 0 до 1: точки [время, "#rrggbb", прозрачность]. Отдаёт уже линейный цвет: так его ждёт видеокарта.</summary>
public sealed class Gradient
{
    private readonly Vector4[] values = new Vector4[Ramp.Steps];

    private Gradient(List<(float Time, Vector4 Color)> keys, float glow)
    {
        for (int i = 0; i < Ramp.Steps; i++)
            values[i] = At(keys, i / (Ramp.Steps - 1f)) * new Vector4(glow, glow, glow, 1);
    }

    public IReadOnlyList<Vector4> Values => values;

    public static Gradient Read(JsonElement json, float glow)
    {
        var keys = new List<(float, Vector4)>();
        if (json.ValueKind == JsonValueKind.Array)
            foreach (var key in json.EnumerateArray())
                if (key.ValueKind == JsonValueKind.Array && key.GetArrayLength() == 3 && key[0].ValueKind == JsonValueKind.Number && key[2].ValueKind == JsonValueKind.Number && Parse(key[1].ToString()) is { } color)
                    keys.Add((Math.Clamp(key[0].GetSingle(), 0, 1), new Vector4(color, Math.Clamp(key[2].GetSingle(), 0, 1))));
        if (keys.Count == 0) keys.Add((0, Vector4.One));
        return new Gradient([.. keys.OrderBy(k => k.Item1)], glow);
    }

    public Vector4 At(float part)
    {
        float at = Math.Clamp(part, 0, 1) * (Ramp.Steps - 1);
        int low = Math.Min((int)at, Ramp.Steps - 2);
        return Vector4.Lerp(values[low], values[low + 1], at - low);
    }

    private static Vector3? Parse(string text)
    {
        static float Linear(int channel) => channel / 255f is var c and > .04045f ? MathF.Pow((c + .055f) / 1.055f, 2.4f) : channel / 255f / 12.92f;
        return text.Length == 7 && text[0] == '#' && int.TryParse(text.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb) ? new(Linear(rgb >> 16 & 255), Linear(rgb >> 8 & 255), Linear(rgb & 255)) : null;
    }

    private static Vector4 At(List<(float Time, Vector4 Color)> keys, float time)
    {
        if (time <= keys[0].Time) return keys[0].Color;
        for (int n = 1; n < keys.Count; n++)
            if (time <= keys[n].Time)
                return Vector4.Lerp(keys[n - 1].Color, keys[n].Color, keys[n].Time - keys[n - 1].Time is var span and > 1e-6f ? (time - keys[n - 1].Time) / span : 1);
        return keys[^1].Color;
    }
}
