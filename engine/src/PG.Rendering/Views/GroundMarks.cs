using PG.Core.Terrains;
using Stride.Graphics;

namespace PG.Rendering.Views;

/// <summary>Следы на мягкой земле в памяти видеокарты: их читает шейдер PgTerrainColor.</summary>
public sealed class GroundMarks(GraphicsDevice device)
{
    private const int Band = 32;            // строк за одну отправку

    private Texture? picture;
    private bool used;

    public TrackMap Map { get; } = new();

    /// <summary>Пока никто не наследил, картинка — один чёрный пиксель.</summary>
    public Texture Picture => picture ??= Texture.New2D(device, TrackMap.Side, TrackMap.Side, PixelFormat.R8_UNorm, TextureFlags.ShaderResource);

    /// <summary>Игра идёт: следы бывают только в ней.</summary>
    public void Use() => used = true;

    /// <summary>Перед рисованием: отправить изменившееся.</summary>
    public void Upload(CommandList commands)
    {
        if (!used && picture is null) return;
        bool sent = false;
        for (int row = 0; row < TrackMap.Side; row += Band)
        {
            if (!Map.Dirty.AsSpan(row, Band).Contains(true)) continue;
            Map.Dirty.AsSpan(row, Band).Clear();
            Picture.SetData<byte>(commands, Map.Cells.AsSpan(row * TrackMap.Side, Band * TrackMap.Side), 0, 0, new ResourceRegion(0, row, 0, TrackMap.Side, row + Band, 1));
            sent = true;
        }
        if (sent) commands.ResourceBarrierTransition(Picture, BarrierLayout.ShaderResource);
    }
}
