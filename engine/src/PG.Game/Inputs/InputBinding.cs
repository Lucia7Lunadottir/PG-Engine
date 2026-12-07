using System.Numerics;
using System.Text.Json;
using PG.Core;

namespace PG;

/// <summary>Откуда берётся действие. Новый способ = новый класс + строка в <see cref="Read"/>.</summary>
public abstract class InputBinding
{
    public abstract Vector2 Get(InputSnapshot now);

    public static InputBinding? Read(JsonElement json)
    {
        var c = new ComponentReader(json);
        return c.Text("kind", "") switch
        {
            "control" => new ControlBinding(c.Text("path", ""), c.Float("deadzone", .15f), c.Float("scale", 1f), c.Bool("invertY", false)),
            "keys" => new KeysBinding(c.Text("up", ""), c.Text("down", ""), c.Text("left", ""), c.Text("right", "")),
            _ => null,
        };
    }
}

/// <summary>Одна кнопка, курок, стик или мышь.</summary>
public sealed class ControlBinding(string path, float deadzone, float scale, bool invertY) : InputBinding
{
    // у мыши мёртвой зоны нет: маленькое движение — тоже движение
    private readonly float zone = path.StartsWith("Pad/", StringComparison.Ordinal) ? Math.Clamp(deadzone, 0f, .95f) : 0f;

    public override Vector2 Get(InputSnapshot now)
    {
        var v = now.Vector(path);
        float length = v.Length();
        if (length <= zone) return Vector2.Zero;
        if (zone > 0f) v *= Math.Min(1f, (length - zone) / (1f - zone)) / length;      // сразу за зоной начинаем с нуля, без рывка
        return new Vector2(v.X, invertY ? -v.Y : v.Y) * scale;
    }
}

/// <summary>Четыре клавиши как стик: WASD.</summary>
public sealed class KeysBinding(string up, string down, string left, string right) : InputBinding
{
    public override Vector2 Get(InputSnapshot now)
    {
        var v = new Vector2(now.Value(right) - now.Value(left), now.Value(up) - now.Value(down));
        return v.LengthSquared() > 1f ? Vector2.Normalize(v) : v;       // по диагонали не быстрее
    }
}
