using Stride.Graphics;

namespace PG.EditorHost;

/// <summary>Отдаёт готовую картинку редактору через общую память. У каждого окна (lane: «Сцена» и Game) свои промежуточные картинки.</summary>
public sealed class FrameSender(FrameMemory memory, Messages messages) : IDisposable
{
    private sealed class Lane
    {
        public readonly Texture?[] Staging = new Texture?[2];
        public int Copied;
    }

    private readonly Lane[] lanes = [new(), new()];
    private long offset;

    /// <summary>streams — идёт игра: отдаём прошлый кадр, он уже готов. Ждать нынешний — стоять, пока видеокарта не доделает.</summary>
    public void Send(CommandList commands, Texture picture, bool streams, int lane = 0)
    {
        var l = lanes[Math.Clamp(lane, 0, lanes.Length - 1)];
        Fit(l, picture);
        commands.Copy(picture, l.Staging[l.Copied % l.Staging.Length]!);
        l.Copied++;
        var ready = l.Staging[(streams && l.Copied > 1 ? l.Copied : l.Copied - 1) % l.Staging.Length]!;
        var mapped = commands.MapSubResource(ready, 0, MapMode.Read);
        offset = memory.Write(mapped.DataBox.DataPointer, mapped.DataBox.RowPitch, picture.Width * 4, picture.Height, lane);
        commands.UnmapSubResource(mapped);
    }

    /// <summary>Сказать редактору, где лежит кадр.</summary>
    public void Tell(Texture picture) => messages.Send(new { type = "frame", width = picture.Width, height = picture.Height, offset });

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
            foreach (var texture in l.Staging) texture?.Dispose();
    }
}
