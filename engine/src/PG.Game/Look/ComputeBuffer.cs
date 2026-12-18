using System.Numerics;
using PG.Core.Meshes;

namespace PG;

/// <summary>
/// Массив для вычисления на видеокарте, как ComputeBuffer в Unity: элемент — Vector4 (float4 в шейдере).
/// <code>
/// var points = new ComputeBuffer(10000);
/// points.SetData(start);                   // Vector4[] или Span
/// points.Read = true;                      // хочу видеть посчитанное
/// if (points.GetData(result)) …            // последнее, что вернулось (на пару кадров позже)
/// </code>
/// </summary>
public sealed class ComputeBuffer(int count)
{
    internal RuntimeComputeBuffer Shared { get; } = new(count > 0 ? count : throw new ArgumentOutOfRangeException(nameof(count), "в буфере хотя бы один элемент"));

    public int Count => Shared.Count;

    /// <summary>Положить данные; уйдут видеокарте перед её следующим вычислением.</summary>
    public void SetData(ReadOnlySpan<Vector4> data)
    {
        if (data.Length != Count) throw new ArgumentException($"элементов {data.Length}, а в буфере {Count}", nameof(data));
        Shared.Write(data);
    }

    public void SetData(Vector4[] data) => SetData((ReadOnlySpan<Vector4>)data);

    /// <summary>Возвращать ли посчитанное. Каждый кадр — копия на процессор, поэтому включай, только когда нужно.</summary>
    public bool Read
    {
        get => Shared.Wanted;
        set => Shared.Wanted = value;
    }

    /// <summary>Сколько раз посчитанное уже вернулось: выросло — в GetData новое.</summary>
    public int ReadVersion => Shared.ReadVersion;

    /// <summary>
    /// Последнее посчитанное видеокартой — на пару кадров позже Dispatch: видеокарту не ждём, кадр не замирает.
    /// false — ещё ничего не вернулось (включи <see cref="Read"/>).
    /// </summary>
    public bool GetData(Span<Vector4> into)
    {
        lock (Shared)
        {
            if (Shared.ReadVersion == 0) return false;
            Shared.Read.AsSpan(0, Math.Min(into.Length, Count)).CopyTo(into);
            return true;
        }
    }
}
