using PG.Emitters;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;

namespace PG.Rendering.Views;

/// <summary>
/// Частицы, которые пишет процессор: строки (место, размер, цвет, кадр, направление) уходят видеокарте каждый кадр.
/// Ими же рисуются ленты: следы частиц, LineRenderer, TrailRenderer (стиль Trail — отрезок, повёрнутый к камере).
/// </summary>
public sealed class ParticleRowsPart(GraphicsDevice device, Scene scene, ParticleStyle style, Mesh mesh, Material material) : ParticlePart(device, scene, style, mesh, material)
{
    private ParticleRows[] rows = new ParticleRows[64];
    private int count;

    public Span<ParticleRows> Room(int wanted)
    {
        if (wanted > rows.Length) rows = new ParticleRows[Math.Max(wanted, rows.Length * 2)];
        count = wanted;
        return rows;
    }

    private float[] far = [];

    /// <summary>Прозрачные рисуются от дальних к ближним, иначе дальняя легла бы поверх ближней.</summary>
    public void Sort(System.Numerics.Vector3 eye)
    {
        if (far.Length < count) far = new float[rows.Length];
        for (int i = 0; i < count; i++) far[i] = -(rows[i].Place - eye).LengthSquared();
        Array.Sort(far, rows, 0, count);
    }

    public void Show(Vector3 low, Vector3 high)
    {
        Shown = count > 0;
        Around(low, high);
    }

    protected override void Fill(RenderDrawContext context)
    {
        var table = Table(rows.Length);
        Orders.SetData(context.CommandList, (ReadOnlySpan<uint>)[(uint)Corners, (uint)count, 0, 0, 0]);
        if (count > 0)
            table.SetData(context.CommandList, System.Runtime.InteropServices.MemoryMarshal.Cast<ParticleRows, System.Numerics.Vector4>(rows.AsSpan(0, count)));
        context.CommandList.ResourceBarrierTransition(Orders, BarrierLayout.IndirectArgument);
        context.CommandList.ResourceBarrierTransition(table, BarrierLayout.ShaderResource);
    }
}
