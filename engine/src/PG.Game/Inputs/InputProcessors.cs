using System.Numerics;
using System.Text.Json;
using PG.Core;

namespace PG;

/// <summary>
/// Обработка значения по порядку, как Processors у назначения и у действия: «processors»: [{"name": "Scale", "factor": 2}, …].
/// Clamp (min, max), Invert, InvertVector2 (invertX, invertY), Normalize (min, max, zero), NormalizeVector2, Scale (factor),
/// ScaleVector2 (x, y), AxisDeadzone и StickDeadzone (min, max; ноль — из «Настроек проекта»), InvertVector3, NormalizeVector3,
/// ScaleVector3 (x, y, z). Значение — четыре числа (как в <see cref="InputSnapshot"/>): обработка Vector2 трогает только X и Y.
/// Старые файлы с ключами scale, invertX, invertY, clampMin, clampMax, normalize читаются так же.
/// </summary>
internal sealed class InputProcessors
{
    private readonly List<Func<Vector4, Vector4>> steps = [];

    public static readonly InputProcessors None = new();

    public Vector4 Apply(Vector4 v)
    {
        foreach (var step in steps) v = step(v);
        return v;
    }

    public Vector2 Apply(Vector2 v)
    {
        var full = Apply(new Vector4(v, 0, 0));
        return new Vector2(full.X, full.Y);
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
        if (flip != Vector2.One) steps.Add(v => v * new Vector4(flip, 1, 1));
        float low = c.Float("clampMin", float.NegativeInfinity), high = c.Float("clampMax", float.PositiveInfinity);
        if (low > float.NegativeInfinity || high < float.PositiveInfinity)
            steps.Add(v => new Vector4(Vector2.Clamp(XY(v), new Vector2(low), new Vector2(high)), v.Z, v.W));
        if (c.Bool("normalize", false)) steps.Add(Unit2);
    }

    private static Vector2 XY(Vector4 v) => new(v.X, v.Y);

    private static Vector4 Unit2(Vector4 v) => XY(v).LengthSquared() > 1e-8f ? new Vector4(Vector2.Normalize(XY(v)), v.Z, v.W) : v;

    private static Vector4 Unit3(Vector4 v)
    {
        var xyz = new Vector3(v.X, v.Y, v.Z);
        return xyz.LengthSquared() > 1e-8f ? new Vector4(Vector3.Normalize(xyz), v.W) : v;
    }

    private static Func<Vector4, Vector4>? Make(ComponentReader p)
    {
        float F(string name, float usual) => p.Float(name, usual);
        float Flip(string name) => p.Bool(name, true) ? -1 : 1;
        return p.Text("name", "") switch
        {
            "Clamp" => v => v with { X = Math.Clamp(v.X, F("min", 0), Math.Max(F("min", 0), F("max", 1))) },
            "Invert" => v => -v,
            "InvertVector2" => v => v * new Vector4(Flip("invertX"), Flip("invertY"), 1, 1),
            "InvertVector3" => v => v * new Vector4(Flip("invertX"), Flip("invertY"), Flip("invertZ"), 1),
            "Normalize" => v => v with { X = Normalize(v.X, F("min", 0), F("max", 1), F("zero", 0)) },
            "NormalizeVector2" => Unit2,
            "NormalizeVector3" => Unit3,
            "Scale" => v => v with { X = v.X * F("factor", 1) },
            "ScaleVector2" => v => v * new Vector4(F("x", 1), F("y", 1), 1, 1),
            "ScaleVector3" => v => v * new Vector4(F("x", 1), F("y", 1), F("z", 1), 1),
            "AxisDeadzone" => v => v with { X = Zone(v.X, F("min", 0), F("max", 0)) },
            "StickDeadzone" => v => new Vector4(Stick(XY(v), F("min", 0), F("max", 0)), v.Z, v.W),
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
