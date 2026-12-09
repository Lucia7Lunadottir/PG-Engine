using System.Numerics;
using PG.Core;
using StbImageSharp;
using Stride.Graphics;

namespace PG.Rendering.Views;

/// <summary>
/// Небо из картинки: панорама (HDRI .hdr или обычная), шесть сторон или кубическая карта одной картинкой (крест 4×3, полоса 6×1 или 1×6).
/// Отдаёт кубическую текстуру для фона и цвет неба в любую сторону — для рассеянного света (Plasma, запечка).
/// Цвета линейные; яркость (Intensity) сюда не входит.
/// </summary>
public sealed class SkyPicture
{
    private const int LargestFace = 1024, SmallestFace = 32, BandSteps = 48;
    public static readonly string[] Sides = ["Right", "Left", "Up", "Down", "Front", "Back"];     // +X, −X, +Y, −Y, +Z, −Z

    private sealed record Image(int Width, int Height, Vector3[] Pixels)
    {
        public Vector3 At(float u, float v)
        {
            float x = Math.Clamp(u, 0, 1) * Width - .5f, y = Math.Clamp(v, 0, 1) * Height - .5f;
            int x0 = Math.Clamp((int)MathF.Floor(x), 0, Width - 1), y0 = Math.Clamp((int)MathF.Floor(y), 0, Height - 1);
            int x1 = Math.Min(x0 + 1, Width - 1), y1 = Math.Min(y0 + 1, Height - 1);
            float fx = Math.Clamp(x - x0, 0, 1), fy = Math.Clamp(y - y0, 0, 1);
            var top = Vector3.Lerp(Pixels[y0 * Width + x0], Pixels[y0 * Width + x1], fx);
            var bottom = Vector3.Lerp(Pixels[y1 * Width + x0], Pixels[y1 * Width + x1], fx);
            return Vector3.Lerp(top, bottom, fy);
        }

        public Image Part(int left, int top, int size)
        {
            var part = new Vector3[size * size];
            for (int y = 0; y < size; y++) Array.Copy(Pixels, (top + y) * Width + left, part, y * size, size);
            return new Image(size, size, part);
        }
    }

    private static readonly Dictionary<string, SkyPicture?> Known = [];

    private readonly Image? panorama;
    private readonly Image[] faces = [];
    private readonly float turn;
    private Texture? cube;

    private SkyPicture(Image? panorama, Image[] faces, float turnDegrees)
    {
        (this.panorama, this.faces, turn) = (panorama, faces, turnDegrees * MathF.PI / 180);
        Bands = MeasureBands();
    }

    /// <summary>Верх, горизонт и низ неба в среднем: так его видит рассеянный свет.</summary>
    public (Vector3 Top, Vector3 Horizon, Vector3 Ground) Bands { get; }

    /// <summary>Сторона кубической текстуры: как у картинки, но не больше 1024.</summary>
    public int FaceSize => Math.Clamp(panorama is { } p ? p.Width / 4 : faces[0].Width, SmallestFace, LargestFace);

    /// <summary>null — у неба нет картинки (Type = Gradient) или её не прочитать. find — полный путь файла проекта.</summary>
    public static SkyPicture? Of(ComponentReader c, Func<string, string?> find)
    {
        var type = c.Text("Type", "Gradient");
        string[] files = type switch
        {
            "Panorama" => [c.Text("Panorama", "")],
            "Cubemap" => [c.Text("Cubemap", "")],
            "SixSides" => [.. Sides.Select(s => c.Text(s, ""))],
            _ => [],
        };
        if (files.Length == 0 || files.Any(f => f.Length == 0)) return null;
        var paths = files.Select(find).ToArray();
        if (paths.Any(p => p is null || !GameFiles.Exists(p))) return null;
        var key = $"{type}|{c.Float("Rotation", 0)}|{string.Join('|', paths.Select(p => p + "@" + (File.Exists(p) ? File.GetLastWriteTimeUtc(p!).Ticks : 0)))}";
        if (Known.TryGetValue(key, out var known)) return known;
        try
        {
            var images = paths.Select(p => Read(GameFiles.ReadAllBytes(p!), p!.EndsWith(".hdr", StringComparison.OrdinalIgnoreCase))).ToArray();
            return Known[key] = type switch
            {
                "Panorama" => new SkyPicture(images[0], [], c.Float("Rotation", 0)),
                "Cubemap" => Unfold(images[0]) is { } six ? new SkyPicture(null, six, c.Float("Rotation", 0)) : null,
                _ => new SkyPicture(null, Square(images), c.Float("Rotation", 0)),
            };
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or ArgumentException or InvalidDataException)
        {
            Console.WriteLine($"[Warning] Sky: {e.Message}");
            return Known[key] = null;
        }
    }

    private static Image Read(byte[] file, bool hdr)
    {
        if (hdr)
        {
            var f = ImageResultFloat.FromMemory(file, ColorComponents.RedGreenBlue);
            var pixels = new Vector3[f.Width * f.Height];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Vector3(f.Data[i * 3], f.Data[i * 3 + 1], f.Data[i * 3 + 2]);
            return new Image(f.Width, f.Height, pixels);
        }
        var b = ImageResult.FromMemory(file, ColorComponents.RedGreenBlue);
        var linear = new Vector3[b.Width * b.Height];
        for (int i = 0; i < linear.Length; i++) linear[i] = new Vector3(Linear(b.Data[i * 3]), Linear(b.Data[i * 3 + 1]), Linear(b.Data[i * 3 + 2]));
        return new Image(b.Width, b.Height, linear);
    }

    private static float Linear(byte c) => MathF.Pow(c / 255f, 2.2f);

    /// <summary>Шесть сторон разного размера — к одному, самому большому.</summary>
    private static Image[] Square(Image[] six)
    {
        int size = six.Max(i => Math.Max(i.Width, i.Height));
        return [.. six.Select(i => i.Width == size && i.Height == size ? i : Resize(i, size))];
    }

    private static Image Resize(Image from, int size)
    {
        var pixels = new Vector3[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++) pixels[y * size + x] = from.At((x + .5f) / size, (y + .5f) / size);
        return new Image(size, size, pixels);
    }

    /// <summary>Крест 4×3 (верх над второй, низ под ней) или полоса +X −X +Y −Y +Z −Z. null — непонятная форма.</summary>
    private static Image[]? Unfold(Image all)
    {
        if (all.Width * 3 == all.Height * 4)
        {
            int s = all.Width / 4;
            return [all.Part(2 * s, s, s), all.Part(0, s, s), all.Part(s, 0, s), all.Part(s, 2 * s, s), all.Part(s, s, s), all.Part(3 * s, s, s)];
        }
        if (all.Width == all.Height * 6) return [.. Enumerable.Range(0, 6).Select(n => all.Part(n * all.Height, 0, all.Height))];
        if (all.Height == all.Width * 6) return [.. Enumerable.Range(0, 6).Select(n => all.Part(0, n * all.Width, all.Width))];
        Console.WriteLine($"[Warning] Sky: cubemap {all.Width}×{all.Height} — need a 4×3 cross or a 6×1 strip");
        return null;
    }

    /// <summary>Цвет неба в сторону way (длина любая).</summary>
    public Vector3 Sample(Vector3 way)
    {
        float cos = MathF.Cos(turn), sin = MathF.Sin(turn);
        var d = Vector3.Normalize(new Vector3(way.X * cos - way.Z * sin, way.Y, way.X * sin + way.Z * cos));
        if (panorama is { } p)
            return p.At(.5f + MathF.Atan2(d.X, -d.Z) / (2 * MathF.PI), MathF.Acos(Math.Clamp(d.Y, -1, 1)) / MathF.PI);
        var (face, u, v) = Face(d);
        return faces[face].At((u + 1) / 2, (v + 1) / 2);
    }

    /// <summary>Сторона куба и место на ней, как у видеокарты: v растёт вниз.</summary>
    private static (int Face, float U, float V) Face(Vector3 d)
    {
        float ax = MathF.Abs(d.X), ay = MathF.Abs(d.Y), az = MathF.Abs(d.Z);
        if (ax >= ay && ax >= az) return d.X > 0 ? (0, -d.Z / ax, -d.Y / ax) : (1, d.Z / ax, -d.Y / ax);
        if (ay >= az) return d.Y > 0 ? (2, d.X / ay, d.Z / ay) : (3, d.X / ay, -d.Z / ay);
        return d.Z > 0 ? (4, d.X / az, -d.Y / az) : (5, -d.X / az, -d.Y / az);
    }

    private (Vector3, Vector3, Vector3) MeasureBands()
    {
        Vector3 top = default, horizon = default, ground = default;
        float a = 0, b = 0, c = 0;
        for (int i = 0; i < BandSteps; i++)
            for (int j = 0; j < BandSteps; j++)
            {
                float height = 1 - 2 * (i + .5f) / BandSteps, angle = 2 * MathF.PI * (j + .5f) / BandSteps, ring = MathF.Sqrt(1 - height * height);
                var color = Sample(new Vector3(ring * MathF.Cos(angle), height, ring * MathF.Sin(angle)));
                if (height > .5f) (top, a) = (top + color, a + 1);
                else if (height > -.2f) (horizon, b) = (horizon + color, b + 1);
                else (ground, c) = (ground + color, c + 1);
            }
        return (top / a, horizon / b, ground / c);
    }

    /// <summary>Кубическая текстура для фона: числа с плавающей точкой — яркое солнце HDRI не обрезается.</summary>
    public Texture Cube(GraphicsDevice device)
    {
        if (cube is not null) return cube;
        int size = FaceSize;
        var data = new Half[6][];
        Parallel.For(0, 6, face =>
        {
            var pixels = data[face] = new Half[size * size * 4];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    var way = SkyView.Direction(face, x, y, size);
                    var c = Sample(way with { Z = -way.Z });        // фон Stride смотрит в куб с обратным Z (проверено тестом test_sky_pictures)
                    int at = (y * size + x) * 4;
                    (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]) = ((Half)c.X, (Half)c.Y, (Half)c.Z, (Half)1);
                }
        });
        var handles = data.Select(d => System.Runtime.InteropServices.GCHandle.Alloc(d, System.Runtime.InteropServices.GCHandleType.Pinned)).ToArray();
        try
        {
            var boxes = handles.Select(h => new DataBox(h.AddrOfPinnedObject(), size * 8, size * size * 8)).ToArray();
            return cube = Texture.New(device, TextureDescription.NewCube(size, PixelFormat.R16G16B16A16_Float, TextureFlags.ShaderResource), boxes);
        }
        finally
        {
            foreach (var h in handles) h.Free();
        }
    }
}
