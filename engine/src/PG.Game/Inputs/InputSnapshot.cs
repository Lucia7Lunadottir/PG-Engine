using System.Numerics;

namespace PG;

/// <summary>
/// Что нажато на всех устройствах. Имена: Key/W, Mouse/Left, Mouse/Delta, Pad/South, Pad/LeftStick…
/// Кнопка и курок — число от 0 до 1, стик и мышь — вектор.
/// </summary>
public sealed class InputSnapshot
{
    private readonly Dictionary<string, Vector2> values = [];

    public DeviceKind Device { get; set; }

    /// <summary>Нажатые кнопки; стики и мышь — не кнопки.</summary>
    public IEnumerable<string> Pressed => values.Where(v => v.Value.X >= .5f && !InputBinding.IsMove(v.Key)).Select(v => v.Key);

    public Vector2 Vector(string control) => values.GetValueOrDefault(control);

    /// <summary>Всё, что сейчас нажато или сдвинуто сильнее over: и кнопки, и оси. Для «нажми, чтобы назначить».</summary>
    public IEnumerable<string> Active(float over) => values.Where(v => v.Value.Length() > over).Select(v => v.Key);

    public float Value(string control) => values.GetValueOrDefault(control).X;

    public void Set(string control, float value) => values[control] = new Vector2(value, 0);

    public void Set(string control, Vector2 value) => values[control] = value;

    /// <summary>Отпустить всё, чьё имя начинается так: «Key/», «Pad/».</summary>
    public void Clear(string prefix)
    {
        foreach (var name in values.Keys)
            if (name.StartsWith(prefix, StringComparison.Ordinal)) values[name] = default;
    }
}
