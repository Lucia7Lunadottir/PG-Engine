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

    /// <summary>Сколько секунд ждать после ступени: освобождённое Stride возвращает не сразу.</summary>
    public const double Settle = 2;

    private double lastStep = double.NegativeInfinity;

    /// <summary>Решение по свободной памяти. now — секунды по любым часам, лишь бы шли вперёд.</summary>
    public MemoryVerdict Judge(long? free, double now)
    {
        if (free is not long known) return MemoryVerdict.Unknown;
        if (known >= Low) return MemoryVerdict.Fine;
        if (now - lastStep < Settle) return MemoryVerdict.Wait;
        lastStep = now;
        return MemoryVerdict.Lower;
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
