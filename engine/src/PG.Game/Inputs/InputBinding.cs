using System.Numerics;
using System.Text.Json;
using PG.Core;

namespace PG;

/// <summary>Откуда берётся действие. Новый способ = новый класс + строка в <see cref="Read(JsonElement, Func{string, string})"/>.</summary>
public abstract class InputBinding
{

    private string modifier = "", second = "";
    private Vector2 scale = Vector2.One;
    private float low = float.NegativeInfinity, high = float.PositiveInfinity;     // Clamp
    private bool normalize;

    /// <summary>Кнопки, из которых составлено назначение.</summary>
    public abstract IReadOnlyList<string> Paths { get; }

    public bool IsButton => !Paths.Any(IsMove);

    protected abstract Vector2 Raw(InputSnapshot now);

    /// <summary>Значение назначения: модификаторы зажаты? Потом обработка по порядку: множитель и «наоборот», ограничение, длина 1.</summary>
    public Vector2 Get(InputSnapshot now)
    {
        if (Held(now, modifier) is false || Held(now, second) is false) return Vector2.Zero;
        var v = Raw(now) * scale;
        if (low > float.NegativeInfinity || high < float.PositiveInfinity) v = Vector2.Clamp(v, new Vector2(low), new Vector2(high));
        return normalize && v.LengthSquared() > 1e-8f ? Vector2.Normalize(v) : v;
    }

    private static bool? Held(InputSnapshot now, string control) => control.Length == 0 ? null : now.Value(control) >= InputDefaults.Now.PressPoint;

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
            "control" => new ControlBinding(Path("path"), json.TryGetProperty("deadzone", out _) ? c.Float("deadzone", .15f) : null),
            "keys" => new KeysBinding(Path("up"), Path("down"), Path("left"), Path("right")),
            _ => null,
        };
        if (binding is null) return null;
        float scale = c.Float("scale", 1f);
        (binding.modifier, binding.second) = (c.Text("with", ""), c.Text("with2", ""));
        (binding.low, binding.high, binding.normalize) = (c.Float("clampMin", float.NegativeInfinity), c.Float("clampMax", float.PositiveInfinity), c.Bool("normalize", false));
        binding.scale = new Vector2(c.Bool("invertX", false) ? -scale : scale, c.Bool("invertY", false) ? -scale : scale);
        return binding;
    }
}

/// <summary>Одна кнопка, курок, стик или мышь.</summary>
public sealed class ControlBinding(string path, float? deadzone = null) : InputBinding
{
    private readonly bool device = path.StartsWith("Pad/", StringComparison.Ordinal) || path.StartsWith("Joy/", StringComparison.Ordinal);

    // у мыши мёртвой зоны нет: маленькое движение — тоже движение. Своя зона (обработка «Мёртвая зона») — у любого,
    // иначе у стиков и джойстиков общая из «Настроек проекта»
    private float zone => Math.Clamp(deadzone ?? (device ? InputDefaults.Now.Deadzone : 0f), 0f, .95f);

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
