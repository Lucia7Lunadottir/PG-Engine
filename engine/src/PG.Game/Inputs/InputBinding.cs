using System.Numerics;
using System.Text.Json;
using PG.Core;

namespace PG;

/// <summary>Откуда берётся действие. Новый способ = новый класс + строка в <see cref="Read(JsonElement, Func{string, string})"/>.</summary>
public abstract class InputBinding
{
    private string modifier = "", second = "";
    private InputProcessors processors = InputProcessors.None;

    /// <summary>Кнопки, из которых составлено назначение.</summary>
    public abstract IReadOnlyList<string> Paths { get; }

    public bool IsButton => !Paths.Any(IsMove);

    protected abstract Vector4 Raw(InputSnapshot now);

    /// <summary>Значение назначения (четыре числа: ось, Vector2, Vector3, кватернион): модификаторы зажаты? Потом обработка по порядку.</summary>
    public Vector4 Get(InputSnapshot now) => Held(now, modifier) is false || Held(now, second) is false ? Vector4.Zero : processors.Apply(Raw(now));

    private static bool? Held(InputSnapshot now, string control) => control.Length == 0 ? null : now.Value(control) >= InputDefaults.Now.PressPoint;

    /// <summary>Не кнопка, а движение: стик или мышь.</summary>
    internal static bool IsMove(string path) => Moves.Contains(path) || path.StartsWith("Joy/Axis", StringComparison.Ordinal);

    /// <summary>Движения и оси, а не кнопки: стики, тачпады, гироскоп, наклон, мышь, касания, оси джойстика.</summary>
    private static readonly HashSet<string> Moves =
    [
        "Pad/LeftStick", "Pad/RightStick", "Pad/DPad", "Pad/LeftStickX", "Pad/LeftStickY", "Pad/RightStickX", "Pad/RightStickY",
        "Pad/Touchpad", "Pad/Touchpad2", "Pad/Gyro", "Pad/GyroRoll", "Pad/Tilt", "Mouse/Delta", "Mouse/Wheel", "Mouse/Position",
        "Touch/Position", "Touch/Delta", "Joy/Hat", "Pad/Gyro3", "Pad/Accel", "Pad/Attitude", "Touch/Phase",
    ];

    /// <summary>rename — какую кнопку игрок поставил вместо этой.</summary>
    public static InputBinding? Read(JsonElement json, Func<string, string> rename)
    {
        var c = new ComponentReader(json);
        string Path(string key) => rename(c.Text(key, ""));
        InputBinding? binding = c.Text("kind", "") switch
        {
            "control" => new ControlBinding(Path("path"), json.TryGetProperty("deadzone", out _) ? c.Float("deadzone", .15f) : null),
            "keys" when json.TryGetProperty("up", out _) || json.TryGetProperty("down", out _) =>
                new KeysBinding(Path("up"), Path("down"), Path("left"), Path("right")) { Mode = c.Text("mode", "DigitalNormalized") },
            "keys" => new AxisBinding(Path("left"), Path("right"), c.Float("minValue", -1), c.Float("maxValue", 1), c.Text("whichSideWins", "Neither")),
            _ => null,
        };
        if (binding is null) return null;
        (binding.modifier, binding.second, binding.processors) = (c.Text("with", ""), c.Text("with2", ""), InputProcessors.Read(json));
        return binding;
    }
}

/// <summary>Одна кнопка, курок, стик или мышь.</summary>
public sealed class ControlBinding(string path, float? deadzone = null) : InputBinding
{
    // мёртвая зона — у стиков, курков и осей джойстика; у датчиков (гироскоп, наклон, ориентация) и тачпадов её нет
    private readonly bool stick = (path.StartsWith("Pad/", StringComparison.Ordinal) || path.StartsWith("Joy/", StringComparison.Ordinal)) && !Sensors.Contains(path);

    private static readonly HashSet<string> Sensors = ["Pad/Gyro", "Pad/GyroRoll", "Pad/Gyro3", "Pad/Tilt", "Pad/Accel", "Pad/Attitude", "Pad/Touchpad", "Pad/Touchpad2"];

    public override IReadOnlyList<string> Paths { get; } = path.Length > 0 ? [path] : [];

    // у мыши мёртвой зоны нет: маленькое движение — тоже движение. У стиков и курков — своя (старое поле deadzone)
    // или общая из «Настроек проекта» (от DeadzoneMin до DeadzoneMax, как StickDeadzone у геймпада)
    protected override Vector4 Raw(InputSnapshot now)
    {
        var full = now.Full(path);
        return new Vector4(Zoned(new Vector2(full.X, full.Y)), full.Z, full.W);        // мёртвая зона — у X и Y (стик, курок)
    }

    private Vector2 Zoned(Vector2 v)
    {
        if (deadzone is not { } own) return stick ? InputProcessors.Stick(v, 0, 0) : v;
        float zone = Math.Clamp(own, 0f, .95f), length = v.Length();
        if (length <= zone) return Vector2.Zero;
        return zone > 0f ? v * (Math.Min(1f, (length - zone) / (1f - zone)) / length) : v;      // сразу за зоной начинаем с нуля, без рывка
    }
}

/// <summary>
/// Четыре кнопки как стик (2D Vector): WASD. Mode: DigitalNormalized — по диагонали длина 1; Digital — без этого;
/// Analog — сила нажатия как есть (курки, кнопки с давлением).
/// </summary>
public sealed class KeysBinding(string up, string down, string left, string right) : InputBinding
{
    public string Mode { get; init; } = "DigitalNormalized";

    public override IReadOnlyList<string> Paths { get; } = new[] { up, left, down, right }.Where(p => p.Length > 0).ToList();

    protected override Vector4 Raw(InputSnapshot now) => new(Flat(now), 0, 0);

    private Vector2 Flat(InputSnapshot now)
    {
        float Side(string path) => Mode == "Analog" ? now.Value(path) : now.Value(path) >= InputDefaults.Now.PressPoint ? 1 : 0;
        var v = new Vector2(Side(right) - Side(left), Side(up) - Side(down));
        return Mode == "DigitalNormalized" && v.LengthSquared() > 1e-8f ? Vector2.Normalize(v) : v;
    }
}

/// <summary>Ось из двух кнопок (1D Axis): отрицательная — minValue, положительная — maxValue; обе сразу — по whichSideWins.</summary>
public sealed class AxisBinding(string negative, string positive, float min, float max, string wins) : InputBinding
{
    public override IReadOnlyList<string> Paths { get; } = new[] { negative, positive }.Where(p => p.Length > 0).ToList();

    protected override Vector4 Raw(InputSnapshot now) => new(Flat(now), 0, 0);

    private Vector2 Flat(InputSnapshot now)
    {
        bool minus = now.Value(negative) >= InputDefaults.Now.PressPoint, plus = now.Value(positive) >= InputDefaults.Now.PressPoint;
        float middle = (min + max) / 2;
        float x = (minus, plus) switch
        {
            (true, true) => wins switch { "Positive" => max, "Negative" => min, _ => middle },
            (true, false) => min,
            (false, true) => max,
            _ => middle,
        };
        return new Vector2(x, 0);
    }
}
