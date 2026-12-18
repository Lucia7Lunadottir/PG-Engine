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

/// <summary>Камера, которая рисует в картинку (RenderTexture в PG.Game): откуда смотреть и какой картинкой.</summary>
public sealed class RuntimeCameraPicture(int width, int height)
{
    public int Width { get; } = width;

    public int Height { get; } = height;

    /// <summary>id объекта, с места которого смотреть; пусто — не рисовать.</summary>
    public volatile string Camera = "";

    /// <summary>Угол обзора по вертикали, в градусах.</summary>
    public volatile float FieldOfView = 60;

    public volatile float Near = .1f;

    public volatile float Far = 1000;

    /// <summary>Выключенная не рисуется и ничего не стоит; картинка остаётся последней.</summary>
    public volatile bool Enabled = true;
}

/// <summary>
/// Картинки, которые сделал код игры (Texture2D в PG.Game), — общее место для игры и рисования.
/// Ключ «runtime-texture:3» кладут туда же, где обычно путь к файлу картинки (материал, TextureLink).
/// </summary>
public static class RuntimeTextures
{
    public const string Prefix = "runtime-texture:";

    private static readonly ConcurrentDictionary<string, RuntimePicture> pictures = new();
    private static readonly ConcurrentDictionary<string, RuntimeCameraPicture> cameras = new();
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

    /// <summary>Новая камера в картинку; возвращает ключ.</summary>
    public static string Add(RuntimeCameraPicture camera)
    {
        var key = Prefix + Interlocked.Increment(ref made);
        cameras[key] = camera;
        return key;
    }

    public static RuntimeCameraPicture? Camera(string key) => cameras.GetValueOrDefault(key);

    /// <summary>Все камеры в картинку: ключ и настройки.</summary>
    public static IEnumerable<KeyValuePair<string, RuntimeCameraPicture>> Cameras => cameras;

    /// <summary>Картинка больше не нужна (Texture2D.Dispose).</summary>
    public static void Remove(string key)
    {
        pictures.TryRemove(key, out _);
        cameras.TryRemove(key, out _);
    }

    /// <summary>Игра остановилась: картинки прошлого запуска не нужны.</summary>
    public static void Clear()
    {
        pictures.Clear();
        cameras.Clear();
    }
}
