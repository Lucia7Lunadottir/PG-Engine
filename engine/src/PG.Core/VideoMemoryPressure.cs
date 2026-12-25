namespace PG.Core;

/// <summary>Что делать с качеством картинки, когда видеопамяти мало.</summary>
public enum MemoryVerdict
{
    /// <summary>Видеокарта не сказала, сколько свободно: ничего не менять.</summary>
    Unknown,

    /// <summary>Памяти хватает.</summary>
    Fine,

    /// <summary>Мало, но качество только что снижали: подождать, пока старое освободится.</summary>
    Wait,

    /// <summary>Мало: снизить качество ещё на ступень.</summary>
    Lower,
}

/// <summary>
/// Правила защиты от нехватки видеопамяти, без самой видеокарты (поэтому их проверяют тесты).
/// Stride 4.4.3 под Vulkan не замечает отказа в памяти: картинка остаётся без памяти, видеокарта читает пустой адрес
/// и падает вместе с рабочим столом (Xid 31, её Plasma 23.12). Поэтому до отказа доводить нельзя: снижать качество заранее.
/// </summary>
public sealed class VideoMemoryPressure
{
    public const long Mebibyte = 1024 * 1024;

    /// <summary>Свободно меньше — снижать качество. Остаток нужен рабочему столу и другим программам.</summary>
    public const long Low = 768 * Mebibyte;

    /// <summary>Свободно меньше — новые картинки грузить уменьшенными: последняя черта перед отказом.</summary>
    public const long Floor = 384 * Mebibyte;

    /// <summary>Сколько секунд игры ждать после ступени: освобождённое Stride возвращает не сразу.</summary>
    public const double Settle = 2;

    /// <summary>
    /// Больше этого один кадр не засчитывается. После ступени кадр может стоять секунды (шейдеры, тени),
    /// и без предела следующая ступень шла бы сразу, не увидев, сколько памяти освободила прошлая.
    /// </summary>
    public const double LongestFrame = 0.25;

    private double watched = double.PositiveInfinity;
    private double lastSeen = double.NaN;

    /// <summary>Решение по свободной памяти. Звать каждый кадр; now — секунды по любым часам, лишь бы шли вперёд.</summary>
    public MemoryVerdict Judge(long? free, double now)
    {
        watched += Passed(now);
        if (free is not long known) return MemoryVerdict.Unknown;
        if (known >= Low) return MemoryVerdict.Fine;
        if (watched < Settle) return MemoryVerdict.Wait;
        watched = 0;
        return MemoryVerdict.Lower;
    }

    private double Passed(double now)
    {
        double previous = lastSeen;
        lastSeen = now;
        if (double.IsNaN(previous)) return 0;
        return Math.Min(now - previous, LongestFrame);
    }

    /// <summary>Картинку в bytes грузить уменьшенной: после неё осталось бы меньше черты Floor.</summary>
    public static bool Shrinks(long? free, long bytes)
    {
        if (free is not long known) return false;
        long left = known - bytes;
        return left < Floor;
    }

    /// <summary>Для «Консоли»: байты в мебибайтах, целым числом.</summary>
    public static long InMebibytes(long bytes) => bytes / Mebibyte;
}
