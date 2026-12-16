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
    private readonly Dictionary<(char, int, bool, string), UiGlyph> glyphs = [];
    private readonly Dictionary<(char, bool, string), float> widths = [];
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

    private Func<string, bool, byte[]?> files = static (_, _) => null;
    private readonly Dictionary<(string, bool), stbtt_fontinfo?> faces = [];

    /// <summary>Откуда брать шрифты игры: имя и жирный ли.</summary>
    public Func<string, bool, byte[]?> Files
    {
        set
        {
            files = value;
            faces.Clear();
            widths.Clear();
            Clear();
        }
    }

    private stbtt_fontinfo? Face(string name, bool bold)
    {
        if (name.Length == 0) return null;
        if (faces.TryGetValue((name, bold), out var known)) return known;
        stbtt_fontinfo? made = null;
        try
        {
            if (files(name, bold) is { Length: > 0 } bytes) made = CreateFont(bytes, 0);
            else if (name.Contains("serif", StringComparison.OrdinalIgnoreCase) && !name.Contains("sans", StringComparison.OrdinalIgnoreCase))
                made = Load(bold ? "NotoSerif-Bold.ttf" : "NotoSerif-Regular.ttf");
        }
        catch (Exception e) when (e is IOException or IndexOutOfRangeException or ArgumentException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"font {name}: {e.Message}");
        }
        return faces[(name, bold)] = made;
    }

    private stbtt_fontinfo For(char letter, bool bold, string face)
    {
        if (Face(face, bold) is { } own && stbtt_FindGlyphIndex(own, letter) != 0) return own;
        var usual = fonts[bold ? 1 : 0];
        if (stbtt_FindGlyphIndex(usual, letter) != 0) return usual;
        return Array.Find(spare.Value, f => stbtt_FindGlyphIndex(f, letter) != 0) ?? FromSystem(letter) ?? usual;
    }

    private readonly Dictionary<char, stbtt_fontinfo?> system = [];
    private readonly Dictionary<string, stbtt_fontinfo?> systemFiles = [];

    /// <summary>
    /// Буквы нет ни в одном своём шрифте («＋» у окон редактора, иероглифы): спросить систему, как Qt, — fontconfig знает, какой шрифт
    /// её содержит. Ответ на букву помнится. Нет fontconfig (Windows) или такого шрифта — null.
    /// </summary>
    private stbtt_fontinfo? FromSystem(char letter)
    {
        if (system.TryGetValue(letter, out var known)) return known;
        stbtt_fontinfo? found = null;
        try
        {
            var start = new global::System.Diagnostics.ProcessStartInfo("fc-match", ["-f", "%{file}", $":charset={(int)letter:x}"]) { RedirectStandardOutput = true, RedirectStandardError = true };
            using var run = global::System.Diagnostics.Process.Start(start);
            var file = run?.StandardOutput.ReadToEnd().Trim() ?? "";
            run?.WaitForExit(2000);
            if (file.Length > 0 && File.Exists(file))
            {
                if (!systemFiles.TryGetValue(file, out found))
                {
                    var bytes = File.ReadAllBytes(file);
                    int offset;
                    fixed (byte* at = bytes) offset = stbtt_GetFontOffsetForIndex(at, 0);      // .ttc — несколько шрифтов в файле: первый
                    systemFiles[file] = found = offset >= 0 ? CreateFont(bytes, offset) : null;
                }
                if (found is not null && stbtt_FindGlyphIndex(found, letter) == 0) found = null;
            }
        }
        catch (Exception e) when (e is global::System.ComponentModel.Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException or IndexOutOfRangeException) { }
        return system[letter] = found;
    }

    public float Advance(char letter, float size, bool bold, string face)
    {
        if (!widths.TryGetValue((letter, bold, face), out float width))
        {
            var font = For(letter, bold, face);
            int advance, side;
            stbtt_GetCodepointHMetrics(font, letter, &advance, &side);
            widths[(letter, bold, face)] = width = advance * stbtt_ScaleForMappingEmToPixels(font, 1);
        }
        return width * size;
    }

    /// <summary>size — в настоящих точках экрана.</summary>
    public UiGlyph Glyph(char letter, int size, bool bold, string face)
    {
        if (glyphs.TryGetValue((letter, size, bold, face), out var known)) return known;
        var font = For(letter, bold, face);
        float scale = stbtt_ScaleForMappingEmToPixels(font, size);
        int x0, y0, x1, y1;
        stbtt_GetCodepointBitmapBox(font, letter, scale, scale, &x0, &y0, &x1, &y1);
        int w = x1 - x0, h = y1 - y0;
        if (w <= 0 || h <= 0 || w > Side / 2 || h > Side / 2)
            return glyphs[(letter, size, bold, face)] = default;
        if (x + w + Space > Side) (x, y, row) = (Space, y + row + Space, 0);
        if (y + h + Space > Side) Clear();
        fixed (byte* to = &pixels[y * Side + x]) stbtt_MakeCodepointBitmap(font, to, w, h, Side, scale, scale, letter);
        var made = new UiGlyph((float)x / Side, (float)y / Side, (float)(x + w) / Side, (float)(y + h) / Side, x0, y0, w, h);
        x += w + Space;
        row = Math.Max(row, h);
        dirty = true;
        return glyphs[(letter, size, bold, face)] = made;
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
