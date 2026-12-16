using System.Collections.Concurrent;

namespace PG.Core;

/// <summary>
/// Свои потоки для долгой фоновой работы (свет: таблица кластеров, точки, решение). Общий пул потоков .NET делит с ней
/// Stride: он готовит в нём кадр (Dispatcher) — пока свет занимал пул, подготовка кадра стояла в очереди, рисование
/// 20–60 мс на кадр всё время постройки (её замер 16.12, процессор в энергосбережении). Здесь — отдельные потоки,
/// половина ядер, приоритет ниже обычного: пул остаётся игре.
/// </summary>
public sealed class BackgroundWork : TaskScheduler
{
    public static BackgroundWork Scheduler { get; } = new(Math.Max(1, Environment.ProcessorCount / 2));

    /// <summary>Для Parallel.For: на этих потоках и не больше stated ядер (-1 — все свои).</summary>
    public static ParallelOptions Options(int threads = -1, CancellationToken stop = default) =>
        new() { TaskScheduler = Scheduler, CancellationToken = stop, MaxDegreeOfParallelism = threads <= 0 ? Scheduler.MaximumConcurrencyLevel : Math.Min(threads, Scheduler.MaximumConcurrencyLevel) };

    /// <summary>Как Task.Run, но на своих потоках.</summary>
    public static Task Run(Action work, CancellationToken stop = default) =>
        Task.Factory.StartNew(work, stop, TaskCreationOptions.DenyChildAttach, Scheduler);

    private readonly BlockingCollection<Task> queue = [];
    private readonly int count;

    private BackgroundWork(int threads)
    {
        count = threads;
        for (int i = 0; i < threads; i++)
            new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = $"PG background {i}" }.Start();
    }

    private void Loop()
    {
        foreach (var task in queue.GetConsumingEnumerable()) TryExecuteTask(task);
    }

    public override int MaximumConcurrencyLevel => count;

    protected override void QueueTask(Task task) => queue.Add(task);

    /// <summary>Своё можно доделать сразу на своём же потоке (Parallel.For зовущего); чужое — только через очередь.</summary>
    protected override bool TryExecuteTaskInline(Task task, bool queued) =>
        Thread.CurrentThread.Name?.StartsWith("PG background", StringComparison.Ordinal) == true && !queued && TryExecuteTask(task);

    protected override IEnumerable<Task> GetScheduledTasks() => [.. queue];
}
