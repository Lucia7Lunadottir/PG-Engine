using PG.Rendering.Memory;
using StbImageSharp;
using Stride.Graphics;

namespace PG.Rendering.Assets;

/// <summary>linear — в картинке не цвет, а данные (карта нормалей). Картинка (PNG, JPEG, BMP, TGA) -> текстура с уменьшенными копиями, чтобы вдали не рябило.</summary>
public static class TextureLoader
{
    private const int MaxSize = 8192;
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Texture, object> Averages = [];
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Texture, PG.Core.Impostors.BakePicture> Smalls = [];
    private const int SmallSize = 256;          // копии для запекания impostor: дальнему дереву мелочь листа не видна
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Texture, TextureSettings> Settings = [];

    /// <summary>Как брать точки этой картинки в материале: фильтр и повтор из её настроек.</summary>
    public static TextureSettings SettingsOf(Texture texture) => Settings.TryGetValue(texture, out var found) ? found : new TextureSettings();

    /// <summary>Картинка на процессоре, не больше 256 точек: из неё запекается impostor. null — картинка не наша (видео).</summary>
    public static PG.Core.Impostors.BakePicture? Small(Texture texture) => Smalls.TryGetValue(texture, out var found) ? found : null;

    /// <summary>Средний цвет картинки.</summary>
    public static Stride.Core.Mathematics.Color3 Average(Texture texture) => Averages.TryGetValue(texture, out var found) ? (Stride.Core.Mathematics.Color3)found : new(1f, 1f, 1f);

    /// <summary>Картинка из файла по её настройкам: карта нормалей — без поправки цвета, интерфейс — без уменьшенных копий, крупнее MaxSize — уменьшенной.</summary>
    /// <summary>Для журнала загрузки сцены: мс и число картинок, прочитанных из файлов (17.12).</summary>
    public static long LoadMs, Loaded;

    private readonly struct Timed(long started) : IDisposable
    {
        public void Dispose()
        {
            Interlocked.Add(ref LoadMs, (long)System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            Interlocked.Increment(ref Loaded);
        }
    }

    public static Texture Load(GraphicsDevice device, ReadOnlySpan<byte> file, bool linear = false, TextureSettings? settings = null)
    {
        settings ??= new TextureSettings();
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        using var _ = new Timed(started);
        var image = ImageResult.FromMemory(file.ToArray(), ColorComponents.RedGreenBlueAlpha);
        if (image.Width > MaxSize || image.Height > MaxSize)
            throw new InvalidDataException($"image is larger than {MaxSize} pixels");
        var made = FromPixels(device, image.Data, image.Width, image.Height, linear || settings.Linear, settings.MaxSize, settings.Mipmaps);
        Settings.AddOrUpdate(made, settings);
        return made;
    }

    /// <summary>Готовые точки RGBA → картинка со всеми уменьшенными копиями (mip). Атласы impostor делаются так же.</summary>
    public static Texture FromPixels(GraphicsDevice device, byte[] rgba, int width, int height, bool linear = false, int maxSize = MaxSize, bool mipmaps = true)
    {
        var all = Mips(rgba, width, height);
        int first = all.FindIndex(l => Math.Max(l.Width, l.Height) <= maxSize);         // крупнее предела — с уменьшенной копии
        first = SmallerWhenShort(all, first, mipmaps);
        var levels = all.GetRange(first, mipmaps ? all.Count - first : 1);
        var top = levels[0];
        var smallest = all[^1];
        var pins = levels.Select(l => System.Runtime.InteropServices.GCHandle.Alloc(l.Pixels, System.Runtime.InteropServices.GCHandleType.Pinned)).ToArray();
        try
        {
            var boxes = levels.Select((l, i) => new DataBox(pins[i].AddrOfPinnedObject(), l.Width * 4, l.Width * l.Height * 4)).ToArray();
            var made = Texture.New(device, TextureDescription.New2D(top.Width, top.Height, levels.Count, linear ? PixelFormat.R8G8B8A8_UNorm : PixelFormat.R8G8B8A8_UNorm_SRgb, TextureFlags.ShaderResource), boxes);
            VideoMemory.Spent(Bytes(all, first, mipmaps));
            var last = smallest.Pixels;
            Averages.Add(made, new Stride.Core.Mathematics.Color3(last[0] / 255f, last[1] / 255f, last[2] / 255f));
            var small = all.First(l => Math.Max(l.Width, l.Height) <= SmallSize);
            Smalls.Add(made, new PG.Core.Impostors.BakePicture(small.Width, small.Height, small.Pixels));
            return made;
        }
        finally
        {
            foreach (var pin in pins) pin.Free();
        }
    }

    /// <summary>Не мельче этого картинка уменьшается от нехватки видеопамяти: мыльная картинка лучше упавшей видеокарты.</summary>
    private const int ShortSize = 256;

    /// <summary>Видеопамяти почти нет — начать с уменьшенной копии (Memory/VideoMemory.cs).</summary>
    private static int SmallerWhenShort(List<(byte[] Pixels, int Width, int Height)> all, int first, bool mipmaps)
    {
        int asked = first;
        long? free = VideoMemory.Free;
        while (first + 1 < all.Count && Math.Max(all[first].Width, all[first].Height) > ShortSize
               && PG.Core.VideoMemoryPressure.Shrinks(free, Bytes(all, first, mipmaps)))
            first++;
        if (first != asked)
            VideoMemory.WarnOnce("textures", $"Мало видеопамяти (свободно {VideoMemory.Described(free)}): картинки грузятся уменьшенными.");
        return first;
    }

    /// <summary>Сколько байт займёт картинка, начиная с уровня first.</summary>
    private static long Bytes(List<(byte[] Pixels, int Width, int Height)> all, int first, bool mipmaps)
    {
        int last = mipmaps ? all.Count : first + 1;
        long total = 0;
        for (int index = first; index < last; index++)
            total += (long)all[index].Width * all[index].Height * 4;
        return total;
    }

    private static List<(byte[] Pixels, int Width, int Height)> Mips(byte[] pixels, int width, int height)
    {
        var result = new List<(byte[], int, int)> { (pixels, width, height) };
        while (width > 1 || height > 1)
        {
            int w = Math.Max(1, width / 2), h = Math.Max(1, height / 2);
            var small = new byte[w * h * 4];
            var (big, bigWidth, bigHeight) = (pixels, width, height);
            // строки независимы — на всех ядрах; мелкие уровни — в один поток (раздать дороже, чем посчитать). 17.12: 20 картинок
            // её Main грузились 1,7 с в один поток
            void Row(int y)
            {
                int y0 = Math.Min(y * 2, bigHeight - 1), y1 = Math.Min(y0 + 1, bigHeight - 1);
                for (int x = 0; x < w; x++)
                {
                    int x0 = Math.Min(x * 2, bigWidth - 1), x1 = Math.Min(x0 + 1, bigWidth - 1);
                    for (int c = 0; c < 4; c++)
                        small[(y * w + x) * 4 + c] = (byte)((big[(y0 * bigWidth + x0) * 4 + c] + big[(y0 * bigWidth + x1) * 4 + c]
                                                            + big[(y1 * bigWidth + x0) * 4 + c] + big[(y1 * bigWidth + x1) * 4 + c] + 2) / 4);
                }
            }
            if (w * h >= 128 * 128) Parallel.For(0, h, Row);
            else for (int y = 0; y < h; y++) Row(y);
            result.Add((small, w, h));
            (pixels, width, height) = (small, w, h);
        }
        return result;
    }
}
