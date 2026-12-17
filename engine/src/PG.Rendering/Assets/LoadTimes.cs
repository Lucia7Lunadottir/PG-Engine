namespace PG.Rendering.Assets;

/// <summary>
/// Для журнала загрузки сцены (`reset models: …` в журнале движка): сколько миллисекунд ушло на модели и на упрощение их
/// сеток. Её 17.12: Play «бесконечно грузится» — нужно знать, что именно долго.
/// </summary>
public static class LoadTimes
{
    public static long ModelMs, SimplifyMs;

    public static Span Models() => new(0);

    public static Span Simplify() => new(1);

    /// <summary>Отрезок времени: с создания до Dispose — в свой счётчик.</summary>
    public readonly struct Span(int kind) : IDisposable
    {
        private readonly long started = System.Diagnostics.Stopwatch.GetTimestamp();

        public void Dispose()
        {
            long ms = (long)System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            if (kind == 0) Interlocked.Add(ref ModelMs, ms);
            else Interlocked.Add(ref SimplifyMs, ms);
        }
    }
}
