using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PG;

/// <summary>
/// Сколько времени уходит на каждую часть кадра. Пока не включён, не стоит почти ничего.
/// Пользуется им только главный поток.
/// </summary>
public sealed class Profiler
{
    private struct Part { public long Frame, Sum, Worst; }

    private readonly Dictionary<string, Part> parts = [];
    private readonly List<float> frames = [];
    private long begun, allocated;

    public bool On { get; private set; }

    /// <summary>Сколько кадров накопилось с прошлого отчёта.</summary>
    public int Count => frames.Count;

    public void Turn(bool on)
    {
        On = on;
        Forget();
        begun = 0;
    }

    /// <summary>Кадр начался.</summary>
    public void Begin()
    {
        if (!On) return;
        if (frames.Count == 0) allocated = GC.GetTotalAllocatedBytes();
        begun = Stopwatch.GetTimestamp();
    }

    /// <summary>Засечь время; ноль — профайлер выключен.</summary>
    public long Start() => On ? Stopwatch.GetTimestamp() : 0;

    public void End(string name, long start)
    {
        if (start == 0 || !On) return;
        CollectionsMarshal.GetValueRefOrAddDefault(parts, name, out _).Frame += Stopwatch.GetTimestamp() - start;
    }

    /// <summary>Готовое время части, мс: так приходят замеры видеокарты — с опозданием на пару кадров, уже посчитанные.</summary>
    public void Add(string name, double milliseconds)
    {
        if (On)
            CollectionsMarshal.GetValueRefOrAddDefault(parts, name, out _).Frame += (long)(milliseconds * Stopwatch.Frequency / 1000.0);
    }

    /// <summary>Кадр готов.</summary>
    public void Finish()
    {
        if (!On || begun == 0) return;
        frames.Add(Milliseconds(Stopwatch.GetTimestamp() - begun));
        begun = 0;
        foreach (var name in parts.Keys)
        {
            ref var part = ref CollectionsMarshal.GetValueRefOrNullRef(parts, name);
            part.Sum += part.Frame;
            part.Worst = Math.Max(part.Worst, part.Frame);
            part.Frame = 0;
        }
    }

    /// <summary>Что накопилось; дальше счёт с нуля.</summary>
    public ProfileReport Take()
    {
        int count = Math.Max(1, frames.Count);
        var report = new ProfileReport([.. frames],
            parts.ToDictionary(p => p.Key, p => new[] { Milliseconds(p.Value.Sum) / count, Milliseconds(p.Value.Worst) }),
            (GC.GetTotalAllocatedBytes() - allocated) / count);
        Forget();
        return report;
    }

    private void Forget()
    {
        frames.Clear();
        parts.Clear();
    }

    private static float Milliseconds(long ticks) => (float)(ticks * 1000.0 / Stopwatch.Frequency);
}

/// <param name="Frames">Длина каждого кадра, мс.</param>
/// <param name="Parts">Часть кадра: в среднем и худший раз, мс.</param>
/// <param name="Garbage">Мусор за кадр, байт.</param>
public sealed record ProfileReport(float[] Frames, Dictionary<string, float[]> Parts, long Garbage);
