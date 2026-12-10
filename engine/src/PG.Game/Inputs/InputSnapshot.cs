using System.Numerics;

namespace PG;

/// <summary>
/// Что нажато на всех устройствах. Имена: Key/W, Mouse/Left, Mouse/Delta, Pad/South, Pad/LeftStick…
/// Кнопка и курок — число от 0 до 1, стик и мышь — вектор, гироскоп и наклон — три числа, ориентация — кватернион.
/// Хранится четырьмя числами: Control Type Input System (Axis, Vector2, Vector3, Quaternion, Integer) — одно хранилище.
/// </summary>
public sealed class InputSnapshot
{
    private readonly Dictionary<string, Vector4> values = [];

    public DeviceKind Device { get; set; }

    /// <summary>Нажатые кнопки; стики и мышь — не кнопки.</summary>
    public IEnumerable<string> Pressed => values.Where(v => v.Value.X >= .5f && !InputBinding.IsMove(v.Key)).Select(v => v.Key);

    public Vector2 Vector(string control) { var v = values.GetValueOrDefault(control); return new Vector2(v.X, v.Y); }

    /// <summary>Все четыре числа: у Vector3 — x, y, z; у кватерниона — x, y, z, w.</summary>
    public Vector4 Full(string control) => values.GetValueOrDefault(control);

    /// <summary>Всё, что сейчас нажато или сдвинуто сильнее over: и кнопки, и оси. Для «нажми, чтобы назначить».</summary>
    public IEnumerable<string> Active(float over) => values.Where(v => new Vector3(v.Value.X, v.Value.Y, v.Value.Z).Length() > over).Select(v => v.Key);

    public float Value(string control) => values.GetValueOrDefault(control).X;

    public void Set(string control, float value) => values[control] = new Vector4(value, 0, 0, 0);

    public void Set(string control, Vector2 value) => values[control] = new Vector4(value, 0, 0);

    public void Set(string control, Vector3 value) => values[control] = new Vector4(value, 0);

    public void Set(string control, Quaternion value) => values[control] = new Vector4(value.X, value.Y, value.Z, value.W);

    /// <summary>Отпустить всё, чьё имя начинается так: «Key/», «Pad/».</summary>
    public void Clear(string prefix)
    {
        foreach (var name in values.Keys)
            if (name.StartsWith(prefix, StringComparison.Ordinal)) values[name] = default;
    }
}
