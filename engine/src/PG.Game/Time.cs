namespace PG;

/// <summary>Время игры.</summary>
public struct Time
{
    /// <summary>Секунд с прошлого кадра.</summary>
    public float Delta;

    /// <summary>Секунд с начала игры.</summary>
    public float Total;

    /// <summary>Секунд с прошлого кадра по настоящим часам: Scale на них не действует. Для меню и таймеров, которые идут и на паузе.</summary>
    public float UnscaledDelta;

    /// <summary>
    /// Как быстро идёт игра, как Time.timeScale в Unity: 1 — обычно, 0.5 — замедление, 0 — мир стоит (а интерфейс, ввод и камера работают).
    /// Действует на Delta, физику, анимацию, частицы и навигацию.
    /// </summary>
    public static float Scale
    {
        get => scale;
        set => scale = float.IsFinite(value) ? Math.Clamp(value, 0, 100) : 1;
    }

    private static float scale = 1;
}
