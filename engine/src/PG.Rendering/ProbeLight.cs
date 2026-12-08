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
    private const int Head = 5;

    private readonly Vector4[] sky = new Vector4[3];
    private (ProbeGrid Grid, Probe[] Probes, float Power)? baked;
    private Buffer? buffer;

    /// <summary>Без запечённого света шейдер берёт обычный свет неба.</summary>
    public Buffer Buffer => buffer ??= Buffer.Structured.New(device, Rows(), true);

    public IReadOnlyList<Vector4> Sky => sky;

    /// <summary>Буфер, в который видеокарта сама пишет живой свет; null — точек не столько.</summary>
    public Buffer? Live(int probes) => baked?.Probes.Length == probes ? Buffer : null;

    private Vector4[] Rows()
    {
        var rows = new Vector4[Head + Math.Max(1, baked?.Probes.Length ?? 0) * 3];
        sky.CopyTo(rows, 2);
        if (baked is not { } light) return rows;
        rows[0] = new Vector4(light.Grid.Start, light.Grid.Step);
        rows[1] = new Vector4(light.Grid.X, light.Grid.Y, light.Grid.Z, light.Power);
        for (int i = 0; i < light.Probes.Length; i++)
            (rows[Head + i * 3], rows[Head + 1 + i * 3], rows[Head + 2 + i * 3]) = (light.Probes[i].R, light.Probes[i].G, light.Probes[i].B);
        return rows;
    }

    public void Show(ProbeGrid grid, Probe[] probes, float power) => (baked, buffer) = ((grid, probes, power), null);       // прежний буфер может ещё рисоваться: его уберёт сборщик мусора

    /// <summary>Точки для живого света: сначала тёмные. Сетка та же — свет не мигает, а продолжается.</summary>
    public void ShowLive(ProbeGrid grid, float power)
    {
        if (baked is { } now && now.Grid == grid && now.Power == power) return;
        Show(grid, new Probe[grid.Count], power);
    }

    public void Clear() => (baked, buffer) = (null, null);

    /// <summary>Какое небо отражать. Цвета линейные.</summary>
    public void ShowSky(System.Numerics.Vector3 top, System.Numerics.Vector3 horizon, System.Numerics.Vector3 ground)
    {
        (sky[0], sky[1], sky[2]) = (new Vector4(top, 1), new Vector4(horizon, 1), new Vector4(ground, 1));
        buffer = null;
    }
}

/// <summary>Отдаёт запечённый свет каждому, кого рисуют.</summary>
public sealed class ProbeLightFeature(ProbeLight light, LiveLight live) : SubRenderFeature
{
    private LogicalGroupReference group;

    protected override void InitializeCore() => group = ((RootEffectRenderFeature)RootRenderFeature).CreateViewLogicalGroup("PgBaked");

    public override void Prepare(RenderDrawContext context)
    {
        live.Run(context);
        foreach (var view in RenderSystem.Views)
            foreach (var layout in view.Features[RootRenderFeature.Index].Layouts)
            {
                var place = layout.GetLogicalGroup(group);
                if (place.Hash == ObjectId.Empty) continue;
                layout.Entries[view.Index].Resources.DescriptorSet.SetShaderResourceView(place.DescriptorSlotStart, light.Buffer);
            }
    }
}
