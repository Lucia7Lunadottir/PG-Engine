using System.IO.MemoryMappedFiles;

namespace PG.EditorHost;

/// <summary>Общая память, через которую редактор получает картинку.</summary>
public sealed class FrameMemory(string path) : IDisposable
{
    private MemoryMappedFile? file;
    private MemoryMappedViewAccessor? view;
    private long capacity;

    public void Write(ReadOnlySpan<byte> pixels)
    {
        if (pixels.Length > capacity) Grow(pixels.Length);
        var target = view!.SafeMemoryMappedViewHandle;
        target.WriteSpan(0, pixels);
    }

    private void Grow(long size)
    {
        Dispose();
        // файл мог остаться от прошлого запуска и быть больше: уменьшать его нельзя
        capacity = Math.Max(size, File.Exists(path) ? new FileInfo(path).Length : 0);
        file = MemoryMappedFile.CreateFromFile(path, FileMode.OpenOrCreate, null, capacity);
        view = file.CreateViewAccessor(0, capacity);
    }

    public void Dispose()
    {
        view?.Dispose();
        file?.Dispose();
        (view, file, capacity) = (null, null, 0);
    }
}
