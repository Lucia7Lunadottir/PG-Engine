using PG.Core.Meshes;

namespace PG;

/// <summary>
/// Картинка из кода, как Texture2D в Unity: читать и ставить пиксели, потом <see cref="Apply"/> — и видеокарта видит новое.
/// <code>
/// var map = new Texture2D(64, 64);
/// map.SetPixel(10, 20, Color.red);                    // x — слева направо, y — снизу вверх, как в Unity
/// map.Apply();
/// self.MeshRenderer.SetTexture(map);                  // картинка на объекте; или Renderer.SetTexture(obj, map)
///
/// var photo = Texture2D.Load(Photo);                  // public TextureLink Photo; — прочитать пиксели файла
/// Color under = photo.GetPixel(x, y);
/// </code>
/// Мини-карта, туман войны, следы краски, карта высот, генерация узоров.
/// Ставить пиксели можно сколько угодно; видеокарте картинка уходит раз в кадр и только после Apply.
/// </summary>
public sealed class Texture2D : IDisposable
{
    private readonly byte[] pixels;
    private readonly RuntimePicture shown;

    public Texture2D(int width, int height)
    {
        if (width <= 0 || height <= 0 || width > 8192 || height > 8192)
            throw new ArgumentOutOfRangeException(nameof(width), $"размер картинки {width}×{height}: можно от 1 до 8192");
        Width = width;
        Height = height;
        pixels = new byte[width * height * 4];
        shown = new RuntimePicture(width, height);
        Key = RuntimeTextures.Add(shown);
    }

    public int Width { get; }

    public int Height { get; }

    /// <summary>Ключ картинки для движка: его кладут туда, где обычно путь к файлу.</summary>
    public string Key { get; }

    /// <summary>Как ссылка на картинку: годится везде, где принимают TextureLink.</summary>
    public TextureLink Link => new(Key);

    /// <summary>Пиксели файла картинки. Файл нельзя прочитать — ошибка словами.</summary>
    public static Texture2D Load(TextureLink file)
    {
        var picture = World.Current?.Renderer?.LoadPicture(file.Path)
                      ?? throw new InvalidOperationException($"картинку «{file.Path}» не прочитать: нет файла или игра не идёт");
        var texture = new Texture2D(picture.Width, picture.Height);
        picture.Pixels.CopyTo(texture.pixels, 0);
        texture.Apply();
        return texture;
    }

    public Color GetPixel(int x, int y)
    {
        int at = Index(x, y);
        return new Color(pixels[at] / 255f, pixels[at + 1] / 255f, pixels[at + 2] / 255f, pixels[at + 3] / 255f);
    }

    public void SetPixel(int x, int y, Color color)
    {
        int at = Index(x, y);
        pixels[at] = Byte(color.r);
        pixels[at + 1] = Byte(color.g);
        pixels[at + 2] = Byte(color.b);
        pixels[at + 3] = Byte(color.a);
    }

    /// <summary>Залить всю картинку одним цветом.</summary>
    public void Fill(Color color)
    {
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++) SetPixel(x, y, color);
    }

    /// <summary>Все пиксели строками снизу вверх, как GetPixels в Unity.</summary>
    public Color[] GetPixels()
    {
        var all = new Color[Width * Height];
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++) all[y * Width + x] = GetPixel(x, y);
        return all;
    }

    /// <summary>Пиксели строками снизу вверх; их должно быть Width × Height.</summary>
    public void SetPixels(ReadOnlySpan<Color> all)
    {
        if (all.Length != Width * Height)
            throw new ArgumentException($"пикселей {all.Length}, а нужно {Width}×{Height} = {Width * Height}", nameof(all));
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++) SetPixel(x, y, all[y * Width + x]);
    }

    /// <summary>Отправить поставленные пиксели видеокарте (в ближайший кадр).</summary>
    public void Apply() => shown.Write(pixels);

    /// <summary>Картинка больше не нужна: движок её забудет.</summary>
    public void Dispose() => RuntimeTextures.Remove(Key);

    /// <summary>y снизу вверх, как в Unity; в памяти строки идут сверху вниз, как в файле.</summary>
    private int Index(int x, int y)
    {
        if ((uint)x >= (uint)Width || (uint)y >= (uint)Height)
            throw new ArgumentOutOfRangeException(nameof(x), $"точка ({x}, {y}) за краем картинки {Width}×{Height}");
        int row = Height - 1 - y;
        return (row * Width + x) * 4;
    }

    private static byte Byte(float value) => (byte)MathF.Round(Math.Clamp(value, 0, 1) * 255);
}
