using PG.Core.Baking;
using Stride.Core.Storage;
using Stride.Graphics;
using Stride.Rendering;
using Buffer = Stride.Graphics.Buffer;
using Vector4 = System.Numerics.Vector4;

namespace PG.Rendering;

/// <summary>Запечённый свет в памяти видеокарты: его читает шейдер LightSimpleAmbient.</summary>
public sealed class ProbeLight(GraphicsDevice device)
{
    private Buffer? buffer;

    /// <summary>Пустой — света нет, и шейдер берёт обычный свет неба.</summary>
    public Buffer Buffer => buffer ??= Buffer.Structured.New(device, new Vector4[8]);

    public void Show(ProbeGrid grid, Probe[] probes, float power)
    {
        var rows = new Vector4[2 + probes.Length * 3];
        rows[0] = new Vector4(grid.Start, grid.Step);
        rows[1] = new Vector4(grid.X, grid.Y, grid.Z, power);
        for (int i = 0; i < probes.Length; i++) (rows[2 + i * 3], rows[3 + i * 3], rows[4 + i * 3]) = (probes[i].R, probes[i].G, probes[i].B);
        buffer = Buffer.Structured.New(device, rows);       // прежний может ещё рисоваться: его уберёт сборщик мусора
    }

    public void Clear() => buffer = null;
}

/// <summary>Отдаёт запечённый свет каждому, кого рисуют.</summary>
public sealed class ProbeLightFeature(ProbeLight light) : SubRenderFeature
{
    private LogicalGroupReference group;

    protected override void InitializeCore() => group = ((RootEffectRenderFeature)RootRenderFeature).CreateViewLogicalGroup("PgBaked");

    public override void Prepare(RenderDrawContext context)
    {
        foreach (var view in RenderSystem.Views)
            foreach (var layout in view.Features[RootRenderFeature.Index].Layouts)
            {
                var place = layout.GetLogicalGroup(group);
                if (place.Hash == ObjectId.Empty) continue;
                layout.Entries[view.Index].Resources.DescriptorSet.SetShaderResourceView(place.DescriptorSlotStart, light.Buffer);
            }
    }
}
