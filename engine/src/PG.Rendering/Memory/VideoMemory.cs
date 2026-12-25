using Stopwatch = System.Diagnostics.Stopwatch;
using PG.Core;

namespace PG.Rendering.Memory;

/// <summary>
/// Сколько видеопамяти свободно — одно место на весь движок. Видеокарту спрашивает не чаще четырёх раз в секунду;
/// между вопросами вычитает то, что движок взял сам (Spent), чтобы загрузка сцены не проскочила черту за один кадр.
/// Можно звать из любого потока.
/// </summary>
public static class VideoMemory
{
    private const double AskEvery = 0.25;

    private static readonly object gate = new();
    private static readonly HashSet<string> said = [];
    private static VulkanMemoryBudget? reader;
    private static long? lastFree;
    private static long askedAt;
    private static long spentSince;

    /// <summary>
    /// Для проверки защиты без настоящей нехватки: PG_VIDEO_MEMORY_FREE=600 — движок считает, что свободно 600 МБ
    /// (минус то, что взял сам). Настоящая видеокарта при этом не трогается.
    /// </summary>
    private static readonly long? pretended = ReadPretended();

    /// <summary>Начать следить за видеокартой с этим именем (GraphicsDevice.Adapter.Description). Один раз при запуске.</summary>
    public static void Watch(string adapterName)
    {
        lock (gate)
        {
            if (reader is not null) return;
            try
            {
                reader = new VulkanMemoryBudget(adapterName);
            }
            catch (Exception failure) when (failure is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
            {
                return;
            }
            if (!reader.Works)
                Warn($"Видеокарта «{adapterName}» не говорит, сколько у неё свободной памяти: защита от нехватки выключена.");
        }
    }

    /// <summary>Сколько байт ещё можно взять; null — неизвестно.</summary>
    public static long? Free
    {
        get
        {
            lock (gate)
            {
                if (pretended is long pretend) return pretend - spentSince;
                bool stale = Stopwatch.GetElapsedTime(askedAt).TotalSeconds >= AskEvery;
                if (stale && reader is { Works: true })
                {
                    lastFree = reader.Free();
                    askedAt = Stopwatch.GetTimestamp();
                    spentSince = 0;
                }
                return lastFree - spentSince;
            }
        }
    }

    /// <summary>Движок только что взял столько байт: учесть до следующего вопроса видеокарте.</summary>
    public static void Spent(long bytes)
    {
        lock (gate) spentSince += bytes;
    }

    /// <summary>Предупреждение в «Консоль» один раз за запуск на каждый key.</summary>
    public static void WarnOnce(string key, string message)
    {
        lock (gate)
            if (!said.Add(key)) return;
        Warn(message);
    }

    /// <summary>Предупреждение в «Консоль» (в собранной игре — в её журнал).</summary>
    public static void Warn(string message) => Console.WriteLine("[Warning] " + message);

    /// <summary>Ошибка в «Консоль» (в собранной игре — в её журнал).</summary>
    public static void Error(string message) => Console.WriteLine("[Error] " + message);

    private static long? ReadPretended()
    {
        var text = Environment.GetEnvironmentVariable("PG_VIDEO_MEMORY_FREE");
        if (!long.TryParse(text, out long mebibytes)) return null;
        Warn($"PG_VIDEO_MEMORY_FREE: считаю, что свободно {mebibytes} МБ видеопамяти (проверка защиты).");
        return mebibytes * VideoMemoryPressure.Mebibyte;
    }

    /// <summary>Свободно — для «Консоли»: «612 МБ».</summary>
    public static string Described(long? free) => free is long known ? $"{VideoMemoryPressure.InMebibytes(known)} МБ" : "неизвестно";
}
