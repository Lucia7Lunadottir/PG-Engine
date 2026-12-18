using System.Collections.Concurrent;
using System.Numerics;

namespace PG.Core.Meshes;

/// <summary>
/// Буфер вычисления (ComputeBuffer в PG.Game): float4 на элемент. Код игры кладёт данные и просит прочитать;
/// рисование отправляет их видеокарте и через пару кадров возвращает посчитанное — видеокарту не ждём.
/// Всё — под замком на сам объект: код игры и рисование в разных потоках.
/// </summary>
public sealed class RuntimeComputeBuffer(int count)
{
    public int Count { get; } = count;

    /// <summary>Что положил код: уйдёт видеокарте, когда растёт <see cref="Version"/>.</summary>
    public Vector4[] Data { get; } = new Vector4[count];

    public int Version { get; private set; }

    /// <summary>Посчитанное видеокартой: последнее, что успело вернуться.</summary>
    public Vector4[] Read { get; } = new Vector4[count];

    /// <summary>Сколько раз возвращалось посчитанное (0 — ещё ни разу).</summary>
    public int ReadVersion { get; private set; }

    /// <summary>Код хочет видеть посчитанное: рисование будет возвращать его каждый кадр.</summary>
    public volatile bool Wanted;

    public void Write(ReadOnlySpan<Vector4> data)
    {
        lock (this)
        {
            data.CopyTo(Data);
            Version++;
        }
    }

    /// <summary>Рисование: посчитанное вернулось.</summary>
    public void Arrived(ReadOnlySpan<Vector4> data)
    {
        lock (this)
        {
            data[..Math.Min(data.Length, Count)].CopyTo(Read);
            ReadVersion++;
        }
    }
}

/// <summary>Одно вычисление: какой файл, какие числа и буферы, сколько раз запустить в этом кадре.</summary>
public sealed class RuntimeComputeJob(string file)
{
    public string File { get; } = file;

    /// <summary>Числа по имени свойства (Float — в X, Vector — XYZ).</summary>
    public Dictionary<string, Vector4> Values { get; } = [];

    public Dictionary<string, RuntimeComputeBuffer> Buffers { get; } = [];

    /// <summary>Сколько потоков просили в последний Dispatch; 0 — в этом кадре не запускать.</summary>
    public int Pending;
}

/// <summary>Вычисления кода игры — общее место для игры и рисования.</summary>
public static class RuntimeCompute
{
    private static readonly ConcurrentDictionary<RuntimeComputeJob, byte> jobs = new();

    public static void Add(RuntimeComputeJob job) => jobs[job] = 0;

    public static void Remove(RuntimeComputeJob job) => jobs.TryRemove(job, out _);

    public static IEnumerable<RuntimeComputeJob> Jobs => jobs.Keys;

    /// <summary>Игра остановилась.</summary>
    public static void Clear() => jobs.Clear();
}
