using System.IO.MemoryMappedFiles;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace PG.EditorHost;

/// <summary>
/// Общая память, через которую редактор получает картинку. У каждого окна (lane: «Сцена» и Game) свои два места: пока редактор
/// показывает одно, движок пишет в другое, поэтому картинку никому не нужно копировать лишний раз.
/// </summary>
public sealed unsafe class FrameMemory(string path) : IDisposable
{
    private const int Slots = 2, Lanes = 2;
    private MemoryMappedFile? file;
    private MemoryMappedViewAccessor? view;
    private byte* memory;
    private long capacity;
    private readonly int[] slot = new int[Lanes];
    private long scene;                 // сколько места у одного кадра «Сцены»

    /// <summary>Записать кадр из памяти видеокарты. Возвращает, с какого байта файла он начинается.</summary>
    public long Write(nint source, int rowPitch, int rowBytes, int rows, int lane = 0)
    {
        long size = Align((long)rowBytes * rows);
        lane = Math.Clamp(lane, 0, Lanes - 1);
        if (lane == 0) scene = Math.Max(scene, size);       // места окна Game — сразу за местами «Сцены»; сдвинутся, только если «Сцена» выросла
        long start = lane == 0 ? 0 : scene * Slots;
        if (start + size * Slots > capacity) Grow(start + size * Slots);
        slot[lane] = (slot[lane] + 1) % Slots;
        long offset = start + slot[lane] * size;
        if (rowPitch == rowBytes) StreamCopy((byte*)source, memory + offset, (long)rowBytes * rows);
        else
            for (int y = 0; y < rows; y++)
                StreamCopy((byte*)source + (long)y * rowPitch, memory + offset + (long)y * rowBytes, rowBytes);
        return offset;
    }

    /// <summary>
    /// Память видеокарты не кэшируется, и обычное чтение из неё в двадцать раз медленнее особого
    /// (замер 07.12.2026, кадр 1600×900: 15 мс против 0,7 мс).
    /// </summary>
    private static void StreamCopy(byte* from, byte* to, long count)
    {
        long i = 0;
        if (Avx2.IsSupported && (nint)from % 32 == 0)
            for (; i + 32 <= count; i += 32)
                Vector256.Store(Avx2.LoadAlignedVector256NonTemporal(from + i), to + i);
        else if (Sse41.IsSupported && (nint)from % 16 == 0)
            for (; i + 16 <= count; i += 16)
                Vector128.Store(Sse41.LoadAlignedVector128NonTemporal(from + i), to + i);
        Buffer.MemoryCopy(from + i, to + i, count - i, count - i);
    }

    private static long Align(long size) => (size + 63) / 64 * 64;

    private void Grow(long size)
    {
        Dispose();
        // файл мог остаться от прошлого запуска и быть больше: уменьшать его нельзя
        capacity = Math.Max(size, File.Exists(path) ? new FileInfo(path).Length : 0);
        // редактор открывает тот же файл на чтение и запись (mmap); на Windows без FileShare.ReadWrite он получал отказ
        // и «Сцена» оставалась пустой. На Linux доступ к файлу не запирается, там это ничего не меняет
        var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
        file = MemoryMappedFile.CreateFromFile(stream, null, capacity, MemoryMappedFileAccess.ReadWrite, HandleInheritability.None, leaveOpen: false);
        view = file.CreateViewAccessor(0, capacity);
        view.SafeMemoryMappedViewHandle.AcquirePointer(ref memory);
    }

    public void Dispose()
    {
        if (memory is not null) view!.SafeMemoryMappedViewHandle.ReleasePointer();
        view?.Dispose();
        file?.Dispose();
        memory = null;
        (view, file, capacity) = (null, null, 0);
    }
}
