using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Images;

namespace PG.EditorHost;

/// <summary>
/// Отдаёт готовую картинку редактору через общую память. У каждого окна (lane: «Сцена» и Game) свои промежуточные картинки.
/// Их три: читаем ту, что видеокарта доделала два кадра назад, — процессор не стоит и не ждёт её (её 16.12: 9,6 мс на передачу).
/// Окно на экране меньше картинки игры (Full HD в окошке) — видеокарта сначала уменьшает её до размера окна: копировать меньше.
/// </summary>
public sealed class FrameSender(FrameMemory memory, Messages messages) : IDisposable
{
    private sealed class Lane
    {
        public readonly Texture?[] Staging = new Texture?[3];
        public Texture? Small, Readable;
        public int Copied;
    }

    private readonly Lane[] lanes = [new(), new()];
    private long offset;
    private int sentWidth, sentHeight;
    private readonly ImageScaler shrink = new();

    /// <summary>streams — идёт игра: отдаём прошлый кадр, он уже готов. Ждать нынешний — стоять, пока видеокарта не доделает.</summary>
    /// <param name="shown">Размер окна на экране, точек; null — прислать как есть.</param>
    /// <param name="context">Для уменьшения на видеокарте; null — без него.</param>
    public void Send(CommandList commands, Texture picture, bool streams, int lane = 0, (int Width, int Height)? shown = null, RenderDrawContext? context = null)
    {
        var l = lanes[Math.Clamp(lane, 0, lanes.Length - 1)];
        var source = Shrunk(l, picture, shown, context);
        Fit(l, source);
        commands.Copy(source, l.Staging[l.Copied % l.Staging.Length]!);
        l.Copied++;
        // идёт игра — берём самую старую из трёх: её видеокарта уже точно доделала
        int back = streams ? Math.Min(l.Copied - 1, l.Staging.Length - 1) : 0;
        var ready = l.Staging[(l.Copied - 1 - back) % l.Staging.Length]!;
        var mapped = commands.MapSubResource(ready, 0, MapMode.Read);
        offset = memory.Write(mapped.DataBox.DataPointer, mapped.DataBox.RowPitch, source.Width * 4, source.Height, lane);
        commands.UnmapSubResource(mapped);
        (sentWidth, sentHeight) = (source.Width, source.Height);
    }

    /// <summary>Картинка размером с окно, если окно заметно меньше; иначе — она сама.</summary>
    private Texture Shrunk(Lane l, Texture picture, (int Width, int Height)? shown, RenderDrawContext? context)
    {
        if (shown is not { } s || context is null) return picture;
        int width = Math.Clamp(s.Width, 16, picture.Width), height = Math.Clamp(s.Height, 16, picture.Height);
        if (width * height > picture.Width * picture.Height * 0.8) return picture;
        var input = picture;
        if (!picture.IsShaderResource)                  // картинку игры видеокарта не читает как текстуру — сперва копия, она дешёвая
        {
            if (l.Readable is not { } r || r.Width != picture.Width || r.Height != picture.Height || r.Format != picture.Format)
            {
                l.Readable?.Dispose();
                l.Readable = Texture.New2D(picture.GraphicsDevice, picture.Width, picture.Height, picture.Format, TextureFlags.ShaderResource);
            }
            context.CommandList.Copy(picture, l.Readable);
            input = l.Readable;
        }
        if (l.Small is not { } small || small.Width != width || small.Height != height || small.Format != picture.Format)
        {
            l.Small?.Dispose();
            l.Small = small = Texture.New2D(picture.GraphicsDevice, width, height, picture.Format, TextureFlags.RenderTarget | TextureFlags.ShaderResource);
        }
        shrink.SetInput(input);
        shrink.SetOutput(small);
        shrink.Draw(context);
        return small;
    }

    /// <summary>Сказать редактору, где лежит кадр.</summary>
    public void Tell(Texture picture) => messages.Send(new { type = "frame", width = sentWidth > 0 ? sentWidth : picture.Width, height = sentHeight > 0 ? sentHeight : picture.Height, offset });

    private static void Fit(Lane l, Texture picture)
    {
        if (l.Staging[0] is { } old && old.Width == picture.Width && old.Height == picture.Height) return;
        for (int i = 0; i < l.Staging.Length; i++)
        {
            l.Staging[i]?.Dispose();
            l.Staging[i] = picture.ToStaging();
        }
        l.Copied = 0;
    }

    public void Dispose()
    {
        foreach (var l in lanes)
        {
            foreach (var texture in l.Staging) texture?.Dispose();
            l.Small?.Dispose();
            l.Readable?.Dispose();
        }
        shrink.Dispose();
    }
}
