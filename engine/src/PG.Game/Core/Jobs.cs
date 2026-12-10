namespace PG;

/// <summary>
/// Система считает что-то долгое для каждого объекта: путь, зрение, выбор цели. С этой пометкой её делят между ядрами уже с нескольких
/// десятков объектов; без неё — с нескольких тысяч, потому что раздать лёгкую работу дольше, чем сделать.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class HeavyAttribute : Attribute;

/// <summary>Кусок работы для Jobs.For. Пиши его как struct: тогда мусора не будет.</summary>
public interface IJobFor
{
    void Execute(int index);
}

/// <summary>Свой цикл на нескольких ядрах, как IJobParallelFor: <c>Jobs.For(1000, i =&gt; result[i] = Think(i));</c></summary>
public static class Jobs
{
    private static readonly ParallelOptions Options = new() { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 6) };

    /// <summary>Сколько ядер работает разом.</summary>
    public static int Threads => Options.MaxDegreeOfParallelism;

    /// <summary>
    /// Выполнить body для 0…count−1 и дождаться всех. Каждый номер пишет только в своё место: за этим никто не следит.
    /// portion — сколько номеров ядро берёт за раз: для лёгкой работы больше, для тяжёлой — 1.
    /// </summary>
    public static void For(int count, Action<int> body, int portion = 32)
    {
        if (count <= portion || Threads == 1)
        {
            for (int i = 0; i < count; i++) body(i);
            return;
        }
        portion = Math.Max(1, portion);
        Parallel.For(0, (count + portion - 1) / portion, Options, part =>
        {
            for (int i = part * portion; i < Math.Min(count, (part + 1) * portion); i++) body(i);
        });
    }

    /// <summary>То же, но работа — struct: её вызов компилятор встраивает прямо в цикл.</summary>
    public static void For<T>(int count, T job, int portion = 32) where T : struct, IJobFor
    {
        if (count <= portion || Threads == 1)
        {
            for (int i = 0; i < count; i++) job.Execute(i);
            return;
        }
        portion = Math.Max(1, portion);
        Parallel.For(0, (count + portion - 1) / portion, Options, part =>
        {
            var own = job;
            for (int i = part * portion; i < Math.Min(count, (part + 1) * portion); i++) own.Execute(i);
        });
    }
}
