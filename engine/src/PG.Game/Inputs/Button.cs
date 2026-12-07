namespace PG;

/// <summary>Кнопка.</summary>
public struct Button
{
    /// <summary>Нажата сейчас.</summary>
    public bool Held;

    /// <summary>Нажали именно в этом кадре.</summary>
    public bool Pressed;

    /// <summary>Отпустили именно в этом кадре.</summary>
    public bool Released;

    /// <summary>Сколько секунд держат.</summary>
    public float Time;
}

/// <summary>Чем сейчас играют: по этому выбирают подсказки «A» или «✕».</summary>
public enum DeviceKind { Keyboard, Xbox, PlayStation, Nintendo, Gamepad }
