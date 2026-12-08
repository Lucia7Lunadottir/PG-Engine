using PG.Pages;
using StbTrueTypeSharp;
using Stride.Graphics;
using static StbTrueTypeSharp.StbTrueType;

namespace PG.Rendering.Interface;

/// <summary>Буква в общей картинке: где лежит (доли) и как стоит на строке (точки).</summary>
public readonly record struct UiGlyph(float U0, float V0, float U1, float V1, float X, float Y, float Width, float Height);

/// <summary>Шрифт: рисует буквы нужного размера в одну картинку. Каждая буква рисуется один раз.</summary>
public sealed unsafe class UiFont(GraphicsDevice device)
{
    private const int Side = 1024, Space = 1;

    private readonly stbtt_fontinfo[] fonts = [Load("NotoSans-Regular.ttf"), Load("NotoSans-Bold.ttf")];
    // чего нет в основном шрифте, ищем здесь: руны, стрелки, значки
    private readonly Lazy<stbtt_fontinfo[]> spare = new(() => [Load("NotoSansRunic-Regular.ttf"), Load("NotoSansSymbols-Regular.ttf"), Load("NotoSansSymbols2-Regular.ttf")]);
    private readonly Dictionary<(char, int, bool), UiGlyph> glyphs = [];
    private readonly Dictionary<(char, bool), float> widths = [];
    private readonly byte[] pixels = new byte[Side * Side];
    private Texture? texture;
    private int x = Space, y = Space, row;
    private bool dirty = true;

    private static stbtt_fontinfo Load(string name)
    {
        using var from = typeof(UiFont).Assembly.GetManifestResourceStream(name) ?? throw new FileNotFoundException(name);
        var bytes = new byte[from.Length];
        from.ReadExactly(bytes);
        return CreateFont(bytes, 0);
    }

    private stbtt_fontinfo For(char letter, bool bold)
    {
        var usual = fonts[bold ? 1 : 0];
        if (stbtt_FindGlyphIndex(usual, letter) != 0) return usual;
        return Array.Find(spare.Value, f => stbtt_FindGlyphIndex(f, letter) != 0) ?? usual;
    }

    public float Advance(char letter, float size, bool bold)
    {
        if (!widths.TryGetValue((letter, bold), out float width))
        {
            var font = For(letter, bold);
            int advance, side;
            stbtt_GetCodepointHMetrics(font, letter, &advance, &side);
            widths[(letter, bold)] = width = advance * stbtt_ScaleForMappingEmToPixels(font, 1);
        }
        return width * size;
    }

    /// <summary>size — в настоящих точках экрана.</summary>
    public UiGlyph Glyph(char letter, int size, bool bold)
    {
        if (glyphs.TryGetValue((letter, size, bold), out var known)) return known;
        var font = For(letter, bold);
        float scale = stbtt_ScaleForMappingEmToPixels(font, size);
        int x0, y0, x1, y1;
        stbtt_GetCodepointBitmapBox(font, letter, scale, scale, &x0, &y0, &x1, &y1);
        int w = x1 - x0, h = y1 - y0;
        if (w <= 0 || h <= 0 || w > Side / 2 || h > Side / 2) return glyphs[(letter, size, bold)] = default;
        if (x + w + Space > Side) (x, y, row) = (Space, y + row + Space, 0);
        if (y + h + Space > Side) Clear();
        fixed (byte* to = &pixels[y * Side + x]) stbtt_MakeCodepointBitmap(font, to, w, h, Side, scale, scale, letter);
        var made = new UiGlyph((float)x / Side, (float)y / Side, (float)(x + w) / Side, (float)(y + h) / Side, x0, y0, w, h);
        x += w + Space;
        row = Math.Max(row, h);
        dirty = true;
        return glyphs[(letter, size, bold)] = made;
    }

    /// <summary>Место кончилось: начинаем картинку заново.</summary>
    private void Clear()
    {
        glyphs.Clear();
        Array.Clear(pixels);
        (x, y, row) = (Space, Space, 0);
    }

    public Texture Texture(CommandList commands)
    {
        texture ??= Stride.Graphics.Texture.New2D(device, Side, Side, PixelFormat.R8_UNorm);
        if (dirty) texture.SetData(commands, pixels);
        dirty = false;
        return texture;
    }
}
