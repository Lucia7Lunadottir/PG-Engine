using System.Collections.Concurrent;

namespace PG.Core.Meshes;

/// <summary>Пиксели одной картинки из кода: по 4 байта на точку (красный, зелёный, синий, прозрачность), строки сверху вниз.</summary>
public sealed class RuntimePicture(int width, int height)
{
    public int Width { get; } = width;

    public int Height { get; } = height;

    /// <summary>Пиксели, которые видит рисование. Писать и читать — под замком на сам объект.</summary>
    public byte[] Pixels { get; } = new byte[width * height * 4];

    /// <summary>Растёт с каждым Apply: рисование знает, что пора отправить видеокарте.</summary>
    public int Version { get; private set; }

    /// <summary>Положить новые пиксели (столько же байт).</summary>
    public void Write(ReadOnlySpan<byte> pixels)
    {
        lock (this)
        {
            pixels.CopyTo(Pixels);
            Version++;
        }
    }
}

/// <summary>
/// Картинки, которые сделал код игры (Texture2D в PG.Game), — общее место для игры и рисования.
/// Ключ «runtime-texture:3» кладут туда же, где обычно путь к файлу картинки (материал, TextureLink).
/// </summary>
public static class RuntimeTextures
{
    public const string Prefix = "runtime-texture:";

    private static readonly ConcurrentDictionary<string, RuntimePicture> pictures = new();
    private static int made;

    public static bool Is(string name) => name.StartsWith(Prefix, StringComparison.Ordinal);

    /// <summary>Новая картинка; возвращает ключ.</summary>
    public static string Add(RuntimePicture picture)
    {
        var key = Prefix + Interlocked.Increment(ref made);
        pictures[key] = picture;
        return key;
    }

    public static RuntimePicture? Get(string key) => pictures.GetValueOrDefault(key);

    /// <summary>Картинка больше не нужна (Texture2D.Dispose).</summary>
    public static void Remove(string key) => pictures.TryRemove(key, out _);

    /// <summary>Игра остановилась: картинки прошлого запуска не нужны.</summary>
    public static void Clear() => pictures.Clear();
}
