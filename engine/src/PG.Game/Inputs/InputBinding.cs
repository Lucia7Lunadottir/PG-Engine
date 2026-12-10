using System.Numerics;
using System.Text.Json;
using PG.Core;

namespace PG;

/// <summary>Откуда берётся действие. Новый способ = новый класс + строка в <see cref="Read(JsonElement, Func{string, string})"/>.</summary>
public abstract class InputBinding
{
    private const float PressPoint = .5f;

    private string modifier = "";
    private Vector2 scale = Vector2.One;

    /// <summary>Кнопки, из которых составлено назначение.</summary>
    public abstract IReadOnlyList<string> Paths { get; }

    public bool IsButton => !Paths.Any(IsMove);

    protected abstract Vector2 Raw(InputSnapshot now);

    public Vector2 Get(InputSnapshot now) => modifier.Length > 0 && now.Value(modifier) < PressPoint ? Vector2.Zero : Raw(now) * scale;

    /// <summary>Не кнопка, а движение: стик или мышь.</summary>
    internal static bool IsMove(string path) => Moves.Contains(path) || path.StartsWith("Joy/Axis", StringComparison.Ordinal);

    /// <summary>Движения и оси, а не кнопки: стики, тачпады, гироскоп, наклон, мышь, касания, оси джойстика.</summary>
    private static readonly HashSet<string> Moves =
    [
        "Pad/LeftStick", "Pad/RightStick", "Pad/DPad", "Pad/LeftStickX", "Pad/LeftStickY", "Pad/RightStickX", "Pad/RightStickY",
        "Pad/Touchpad", "Pad/Touchpad2", "Pad/Gyro", "Pad/GyroRoll", "Pad/Tilt", "Mouse/Delta", "Mouse/Wheel", "Mouse/Position",
        "Touch/Position", "Touch/Delta", "Joy/Hat",
    ];

    /// <summary>rename — какую кнопку игрок поставил вместо этой.</summary>
    public static InputBinding? Read(JsonElement json, Func<string, string> rename)
    {
        var c = new ComponentReader(json);
        string Path(string key) => rename(c.Text(key, ""));
        InputBinding? binding = c.Text("kind", "") switch
        {
            "control" => new ControlBinding(Path("path"), c.Float("deadzone", .15f)),
            "keys" => new KeysBinding(Path("up"), Path("down"), Path("left"), Path("right")),
            _ => null,
        };
        if (binding is null) return null;
        float scale = c.Float("scale", 1f);
        binding.modifier = c.Text("with", "");
        binding.scale = new Vector2(c.Bool("invertX", false) ? -scale : scale, c.Bool("invertY", false) ? -scale : scale);
        return binding;
    }
}

/// <summary>Одна кнопка, курок, стик или мышь.</summary>
public sealed class ControlBinding(string path, float deadzone) : InputBinding
{
    // у мыши мёртвой зоны нет: маленькое движение — тоже движение
    private readonly float zone = path.StartsWith("Pad/", StringComparison.Ordinal) || path.StartsWith("Joy/", StringComparison.Ordinal) ? Math.Clamp(deadzone, 0f, .95f) : 0f;

    public override IReadOnlyList<string> Paths { get; } = path.Length > 0 ? [path] : [];

    protected override Vector2 Raw(InputSnapshot now)
    {
        var v = now.Vector(path);
        float length = v.Length();
        if (length <= zone) return Vector2.Zero;
        if (zone > 0f) v *= Math.Min(1f, (length - zone) / (1f - zone)) / length;      // сразу за зоной начинаем с нуля, без рывка
        return v;
    }
}

/// <summary>Четыре клавиши как стик: WASD. Для оси хватает двух: left и right.</summary>
public sealed class KeysBinding(string up, string down, string left, string right) : InputBinding
{
    public override IReadOnlyList<string> Paths { get; } = new[] { up, left, down, right }.Where(p => p.Length > 0).ToList();

    protected override Vector2 Raw(InputSnapshot now)
    {
        var v = new Vector2(now.Value(right) - now.Value(left), now.Value(up) - now.Value(down));
        return v.LengthSquared() > 1f ? Vector2.Normalize(v) : v;       // по диагонали не быстрее
    }
}
