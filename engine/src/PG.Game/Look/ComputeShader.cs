using System.Numerics;
using PG.Core.Meshes;

namespace PG;

/// <summary>
/// Вычисление на видеокарте, как ComputeShader в Unity: тысячи одинаковых расчётов разом (стая, частицы, вода, поле).
/// <code>
/// var move = new ComputeShader(Simulate);             // public ComputeShaderLink Simulate; — файл .pgcompute
/// move.SetBuffer("Points", points);
/// move.SetFloat("Speed", 2);
/// move.Dispatch(points.Count);                         // Kernel — для каждого элемента, в этом кадре
/// </code>
/// Dispatch получает число потоков (не групп, как в Unity): движок сам делит на группы из Options { Group }.
/// Звать каждый кадр можно: новых объектов в памяти не появляется. Ошибка в файле — строка в «Консоли».
/// </summary>
public sealed class ComputeShader : IDisposable
{
    private readonly RuntimeComputeJob job;

    public ComputeShader(ComputeShaderLink file)
    {
        job = new RuntimeComputeJob(file.Path);
        RuntimeCompute.Add(job);
    }

    public void SetFloat(string name, float value) => Set(name, new Vector4(value, 0, 0, 0));

    public void SetVector(string name, Vector3 value) => Set(name, new Vector4(value, 0));

    public void SetBuffer(string name, ComputeBuffer buffer)
    {
        lock (job) job.Buffers[name] = buffer.Shared;
    }

    /// <summary>Запустить Kernel count раз (Id.x от 0 до count − 1) в ближайшем кадре.</summary>
    public void Dispatch(int count)
    {
        lock (job) job.Pending = Math.Max(count, 0);
    }

    /// <summary>Больше не нужно.</summary>
    public void Dispose() => RuntimeCompute.Remove(job);

    private void Set(string name, Vector4 value)
    {
        lock (job) job.Values[name] = value;
    }
}
