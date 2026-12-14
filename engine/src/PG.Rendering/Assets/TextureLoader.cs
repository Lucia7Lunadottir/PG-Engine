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

    /// <summary>Картинка на процессоре, не больше 256 точек: из неё запекается impostor. null — картинка не наша (видео).</summary>
    public static PG.Core.Impostors.BakePicture? Small(Texture texture) => Smalls.TryGetValue(texture, out var found) ? found : null;

    /// <summary>Средний цвет картинки.</summary>
    public static Stride.Core.Mathematics.Color3 Average(Texture texture) => Averages.TryGetValue(texture, out var found) ? (Stride.Core.Mathematics.Color3)found : new(1f, 1f, 1f);

    public static Texture Load(GraphicsDevice device, ReadOnlySpan<byte> file, bool linear = false)
    {
        var image = ImageResult.FromMemory(file.ToArray(), ColorComponents.RedGreenBlueAlpha);
        if (image.Width > MaxSize || image.Height > MaxSize)
            throw new InvalidDataException($"image is larger than {MaxSize} pixels");
        return FromPixels(device, image.Data, image.Width, image.Height, linear);
    }

    /// <summary>Готовые точки RGBA → картинка со всеми уменьшенными копиями (mip). Атласы impostor делаются так же.</summary>
    public static Texture FromPixels(GraphicsDevice device, byte[] rgba, int width, int height, bool linear = false)
    {
        var image = (Width: width, Height: height);
        var levels = Mips(rgba, width, height);
        var pins = levels.Select(l => System.Runtime.InteropServices.GCHandle.Alloc(l.Pixels, System.Runtime.InteropServices.GCHandleType.Pinned)).ToArray();
        try
        {
            var boxes = levels.Select((l, i) => new DataBox(pins[i].AddrOfPinnedObject(), l.Width * 4, l.Width * l.Height * 4)).ToArray();
            var made = Texture.New(device, TextureDescription.New2D(image.Width, image.Height, levels.Count, linear ? PixelFormat.R8G8B8A8_UNorm : PixelFormat.R8G8B8A8_UNorm_SRgb, TextureFlags.ShaderResource), boxes);
            var last = levels[^1].Pixels;
            Averages.Add(made, new Stride.Core.Mathematics.Color3(last[0] / 255f, last[1] / 255f, last[2] / 255f));
            var small = levels.First(l => Math.Max(l.Width, l.Height) <= SmallSize);
            Smalls.Add(made, new PG.Core.Impostors.BakePicture(small.Width, small.Height, small.Pixels));
            return made;
        }
        finally
        {
            foreach (var pin in pins) pin.Free();
        }
    }

    private static List<(byte[] Pixels, int Width, int Height)> Mips(byte[] pixels, int width, int height)
    {
        var result = new List<(byte[], int, int)> { (pixels, width, height) };
        while (width > 1 || height > 1)
        {
            int w = Math.Max(1, width / 2), h = Math.Max(1, height / 2);
            var small = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int x0 = Math.Min(x * 2, width - 1), x1 = Math.Min(x0 + 1, width - 1), y0 = Math.Min(y * 2, height - 1), y1 = Math.Min(y0 + 1, height - 1);
                for (int c = 0; c < 4; c++)
                    small[(y * w + x) * 4 + c] = (byte)((pixels[(y0 * width + x0) * 4 + c] + pixels[(y0 * width + x1) * 4 + c]
                                                        + pixels[(y1 * width + x0) * 4 + c] + pixels[(y1 * width + x1) * 4 + c] + 2) / 4);
            }
            result.Add((small, w, h));
            (pixels, width, height) = (small, w, h);
        }
        return result;
    }
}
