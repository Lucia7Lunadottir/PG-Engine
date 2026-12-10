namespace PG;

/// <summary>Кнопка.</summary>
public struct ButtonControl
{
    /// <summary>Нажата сейчас.</summary>
    public bool Held;

    /// <summary>Нажали именно в этом кадре.</summary>
    public bool Pressed;

    /// <summary>Отпустили именно в этом кадре.</summary>
    public bool Released;

    /// <summary>Сколько секунд держат.</summary>
    public float Time;

    /// <summary>Жест начался: для удержания — кнопку нажали, но ещё не додержали.</summary>
    public bool Started;

    /// <summary>Жест удался именно в этом кадре: додержали, коснулись коротко, нажали дважды. Для обычной кнопки — нажали.</summary>
    public bool Performed;

    /// <summary>Жест сорвался или закончился именно в этом кадре.</summary>
    public bool Canceled;

    /// <summary>Насколько додержали, от 0 до 1: для кружка-подсказки «держи E».</summary>
    public float Progress;
}

/// <summary>Чем сейчас играют: по этому выбирают подсказки «A» или «✕».</summary>
public enum DeviceKind { Keyboard, Xbox, PlayStation, Nintendo, Gamepad, SteamDeck }
