using Stride.Core.Mathematics;
using Stride.Graphics;
using Buffer = Stride.Graphics.Buffer;

namespace PG.Rendering.Views;

/// <summary>Высоты земли в памяти видеокарты: о них ударяются частицы VFX Graph. Земель несколько — берётся та, что под эффектом.</summary>
public sealed class LandHeights(GraphicsDevice device, TerrainView lands) : IDisposable
{
    private readonly Buffer none = Buffer.Structured.New(device, new float[1]);
    private Buffer? heights;
    private TerrainGrid? shown;

    /// <summary>Середина земли и её размер; размер 0 — земли нет.</summary>
    public Vector4 Place { get; private set; }

    /// <summary>Сколько точек по стороне.</summary>
    public int Side { get; private set; }

    public Buffer Heights => heights ?? none;

    /// <summary>Раз в кадр. at — где эффект.</summary>
    public void Find(Vector3 at)
    {
        foreach (var (_, grid, center) in lands.All)
        {
            if (Math.Max(MathF.Abs(at.X - center.X), MathF.Abs(at.Z - center.Z)) > grid.Size / 2) continue;
            (Place, Side) = (new Vector4(center, grid.Size), grid.Side);
            if (ReferenceEquals(shown, grid)) return;
            shown = grid;
            heights = Buffer.Structured.New(device, grid.Heights);          // прежний может ещё рисоваться: его уберёт сборщик мусора
            return;
        }
        Place = default;
    }

    public void Dispose()
    {
        none.Dispose();
        heights?.Dispose();
    }
}
