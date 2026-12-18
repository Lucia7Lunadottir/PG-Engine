using PG.Core;
using PG.Core.Meshes;
using PG.Rendering.Assets;
using Stride.Engine;
using Stride.Graphics;
using Vector3 = System.Numerics.Vector3;

namespace PG.Rendering.Views;

/// <summary>Отметка: у объекта LineRenderer.</summary>
public sealed class LineMark : RibbonMark;

/// <summary>Компонент LineRenderer: лента через точки, которые дал код игры (Lines.Set → RuntimeLines).</summary>
public sealed class LineRendererView(GraphicsDevice device, Scene scene, AssetLibrary assets) : RibbonView(device, scene, assets)
{
    /// <summary>Точки одной линии и их место вдоль неё.</summary>
    private sealed class LineState
    {
        public Vector3[] Points = new Vector3[16];
        public float[] Along = new float[16];
    }

    public override string Component => "LineRenderer";

    protected override RibbonMark NewMark() => new LineMark();

    protected override RibbonLook Read(ComponentReader values) => RibbonLook.Read(values, .1f, 1, "Alpha", false);

    protected override void Draw(RibbonMark mark, Entity entity, float delta)
    {
        var state = mark.State as LineState ?? (LineState)(mark.State = new LineState());
        int count = RuntimeLines.Of(entity.Name).Read(ref state.Points);
        bool loop = mark.Values.Bool("Loop", false) && count > 2;
        if (loop)
        {
            if (state.Points.Length < count + 1) Array.Resize(ref state.Points, count + 1);
            state.Points[count] = state.Points[0];
            count++;
        }
        if (count < 2)
        {
            mark.Ribbon.Hide();
            return;
        }
        if (!mark.Values.Bool("UseWorldSpace", true)) ToWorld(state.Points.AsSpan(0, count), entity);
        if (state.Along.Length < count) state.Along = new float[state.Points.Length];
        Measure(state.Points.AsSpan(0, count), state.Along);
        var along = state.Along;
        mark.Ribbon.Draw(state.Points.AsSpan(0, count), i => along[i], Eye);
    }

    private static void ToWorld(Span<Vector3> points, Entity entity)
    {
        var world = entity.Transform.WorldMatrix.ToNumerics();
        for (int i = 0; i < points.Length; i++) points[i] = Vector3.Transform(points[i], world);
    }

    /// <summary>Место каждой точки вдоль линии, от 0 до 1, по длине пройденного.</summary>
    private static void Measure(ReadOnlySpan<Vector3> points, float[] along)
    {
        float total = 0;
        along[0] = 0;
        for (int i = 1; i < points.Length; i++)
        {
            total += Vector3.Distance(points[i - 1], points[i]);
            along[i] = total;
        }
        if (total <= 0) total = 1;
        for (int i = 0; i < points.Length; i++) along[i] /= total;
    }
}
