using System.Numerics;
using System.Text.Json;
using PG.Core;

namespace PG;

/// <summary>
/// Обработка значения по порядку, как Processors у назначения и у действия: «processors»: [{"name": "Scale", "factor": 2}, …].
/// Clamp (min, max), Invert, InvertVector2 (invertX, invertY), Normalize (min, max, zero), NormalizeVector2, Scale (factor),
/// ScaleVector2 (x, y), AxisDeadzone и StickDeadzone (min, max; ноль — из «Настроек проекта»).
/// Старые файлы с ключами scale, invertX, invertY, clampMin, clampMax, normalize читаются так же.
/// </summary>
internal sealed class InputProcessors
{
    private readonly List<Func<Vector2, Vector2>> steps = [];

    public static readonly InputProcessors None = new();

    public Vector2 Apply(Vector2 v)
    {
        foreach (var step in steps) v = step(v);
        return v;
    }

    public static InputProcessors Read(JsonElement owner)
    {
        var result = new InputProcessors();
        if (owner.ValueKind != JsonValueKind.Object) return result;
        if (owner.TryGetProperty("processors", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var item in list.EnumerateArray())
                if (Make(new ComponentReader(item)) is { } step) result.steps.Add(step);
        result.Legacy(new ComponentReader(owner));
        return result;
    }

    private void Legacy(ComponentReader c)
    {
        float scale = c.Float("scale", 1f);
        var flip = new Vector2(c.Bool("invertX", false) ? -scale : scale, c.Bool("invertY", false) ? -scale : scale);
        if (flip != Vector2.One) steps.Add(v => v * flip);
        float low = c.Float("clampMin", float.NegativeInfinity), high = c.Float("clampMax", float.PositiveInfinity);
        if (low > float.NegativeInfinity || high < float.PositiveInfinity) steps.Add(v => Vector2.Clamp(v, new Vector2(low), new Vector2(high)));
        if (c.Bool("normalize", false)) steps.Add(Unit);
    }

    private static Vector2 Unit(Vector2 v) => v.LengthSquared() > 1e-8f ? Vector2.Normalize(v) : v;

    private static Func<Vector2, Vector2>? Make(ComponentReader p)
    {
        float F(string name, float usual) => p.Float(name, usual);
        return p.Text("name", "") switch
        {
            "Clamp" => v => new Vector2(Math.Clamp(v.X, F("min", 0), Math.Max(F("min", 0), F("max", 1))), v.Y),
            "Invert" => v => -v,
            "InvertVector2" => v => new Vector2(p.Bool("invertX", true) ? -v.X : v.X, p.Bool("invertY", true) ? -v.Y : v.Y),
            "Normalize" => v => new Vector2(Normalize(v.X, F("min", 0), F("max", 1), F("zero", 0)), v.Y),
            "NormalizeVector2" => Unit,
            "Scale" => v => new Vector2(v.X * F("factor", 1), v.Y),
            "ScaleVector2" => v => v * new Vector2(F("x", 1), F("y", 1)),
            "AxisDeadzone" => v => new Vector2(Zone(v.X, F("min", 0), F("max", 0)), v.Y),
            "StickDeadzone" => v => Stick(v, F("min", 0), F("max", 0)),
            _ => null,
        };
    }

    /// <summary>[min…max] в [0…1], а если min ниже zero — в [−1…1].</summary>
    private static float Normalize(float x, float min, float max, float zero)
    {
        if (max <= min) return 0;
        float part = (Math.Clamp(x, min, max) - min) / (max - min);
        return min >= zero ? part : part * 2 - 1;
    }

    /// <summary>Меньше min — ноль, больше max — единица; между — плавно. Нули — из «Настроек проекта».</summary>
    internal static float Zone(float x, float min, float max)
    {
        (min, max) = (min > 0 ? min : InputDefaults.Now.DeadzoneMin, max > 0 ? max : InputDefaults.Now.DeadzoneMax);
        float a = MathF.Abs(x);
        if (a < min) return 0;
        return MathF.Sign(x) * Math.Min(1, (a - min) / Math.Max(1e-4f, max - min));
    }

    internal static Vector2 Stick(Vector2 v, float min, float max)
    {
        float length = v.Length();
        return length < 1e-6f ? Vector2.Zero : v / length * Zone(length, min, max);
    }
}
