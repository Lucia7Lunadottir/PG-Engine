using Stride.Graphics;

namespace PG.EditorHost;

/// <summary>Отдаёт готовую картинку редактору через общую память.</summary>
public sealed class FrameSender(FrameMemory memory, Messages messages) : IDisposable
{
    private readonly Texture?[] staging = new Texture?[2];
    private int copied;

    /// <summary>streams — идёт игра: отдаём прошлый кадр, он уже готов. Ждать нынешний — стоять, пока видеокарта не доделает.</summary>
    public void Send(CommandList commands, Texture picture, bool streams)
    {
        Fit(picture);
        commands.Copy(picture, staging[copied % staging.Length]!);
        copied++;
        var ready = staging[(streams && copied > 1 ? copied : copied - 1) % staging.Length]!;
        var mapped = commands.MapSubResource(ready, 0, MapMode.Read);
        offset = memory.Write(mapped.DataBox.DataPointer, mapped.DataBox.RowPitch, picture.Width * 4, picture.Height);
        commands.UnmapSubResource(mapped);
    }

    private long offset;

    /// <summary>Сказать редактору, где лежит кадр.</summary>
    public void Tell(Texture picture) => messages.Send(new { type = "frame", width = picture.Width, height = picture.Height, offset });

    private void Fit(Texture picture)
    {
        if (staging[0] is { } old && old.Width == picture.Width && old.Height == picture.Height) return;
        for (int i = 0; i < staging.Length; i++)
        {
            staging[i]?.Dispose();
            staging[i] = picture.ToStaging();
        }
        copied = 0;
    }

    public void Dispose()
    {
        foreach (var texture in staging) texture?.Dispose();
    }
}
