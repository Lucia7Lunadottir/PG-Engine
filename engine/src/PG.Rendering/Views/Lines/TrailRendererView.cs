using PG.Core;
using PG.Rendering.Assets;
using Stride.Engine;
using Stride.Graphics;
using Vector3 = System.Numerics.Vector3;

namespace PG.Rendering.Views;

/// <summary>Отметка: у объекта TrailRenderer.</summary>
public sealed class TrailMark : RibbonMark;

/// <summary>Компонент TrailRenderer: движок сам ставит точки за движущимся объектом, хвост тает за Time секунд.</summary>
public sealed class TrailRendererView(GraphicsDevice device, Scene scene, AssetLibrary assets) : RibbonView(device, scene, assets)
{
    private const int MostPoints = 2000;

    /// <summary>Точки следа от старых к новым и сколько каждой лет. Массивы переиспользуются.</summary>
    private sealed class TrailState
    {
        public Vector3[] Points = new Vector3[64];
        public float[] Ages = new float[64];
        public int Count;
        public Vector3[] Drawn = new Vector3[65];
        public float[] Along = new float[65];
    }

    public override string Component => "TrailRenderer";

    protected override RibbonMark NewMark() => new TrailMark();

    protected override RibbonLook Read(ComponentReader values) => RibbonLook.Read(values, 0, 0, "Additive", true);

    protected override void Draw(RibbonMark mark, Entity entity, float delta)
    {
        var state = mark.State as TrailState ?? (TrailState)(mark.State = new TrailState());
        float life = Math.Max(mark.Values.Float("Time", 1), .02f);
        var head = entity.Transform.WorldMatrix.TranslationVector.ToNumerics();
        Age(state, delta, life);
        if (mark.Values.Bool("Emitting", true)) Place(state, head, mark.Values.Float("MinVertexDistance", .1f));
        int count = Gather(state, head, life);
        if (count < 2)
        {
            mark.Ribbon.Hide();
            return;
        }
        var along = state.Along;
        mark.Ribbon.Draw(state.Drawn.AsSpan(0, count), i => along[i], Eye);
    }

    /// <summary>Точки стареют; кому больше life — уходят.</summary>
    private static void Age(TrailState state, float delta, float life)
    {
        int gone = 0;
        for (int i = 0; i < state.Count; i++)
        {
            state.Ages[i] += delta;
            if (state.Ages[i] >= life) gone = i + 1;
        }
        if (gone == 0) return;
        Array.Copy(state.Points, gone, state.Points, 0, state.Count - gone);
        Array.Copy(state.Ages, gone, state.Ages, 0, state.Count - gone);
        state.Count -= gone;
    }

    /// <summary>Объект ушёл от последней точки дальше step — новая точка.</summary>
    private static void Place(TrailState state, Vector3 head, float step)
    {
        if (state.Count > 0 && Vector3.Distance(state.Points[state.Count - 1], head) < step) return;
        if (state.Count == MostPoints) return;
        if (state.Count == state.Points.Length)
        {
            Array.Resize(ref state.Points, state.Count * 2);
            Array.Resize(ref state.Ages, state.Count * 2);
        }
        state.Points[state.Count] = head;
        state.Ages[state.Count] = 0;
        state.Count++;
    }

    /// <summary>Что рисовать: от объекта (начало ленты) к самой старой точке (конец). Место вдоль — по возрасту.</summary>
    private static int Gather(TrailState state, Vector3 head, float life)
    {
        int count = state.Count + 1;
        if (state.Drawn.Length < count)
        {
            state.Drawn = new Vector3[state.Points.Length + 1];
            state.Along = new float[state.Points.Length + 1];
        }
        state.Drawn[0] = head;
        state.Along[0] = 0;
        for (int i = 0; i < state.Count; i++)
        {
            int newest = state.Count - 1 - i;
            state.Drawn[i + 1] = state.Points[newest];
            state.Along[i + 1] = Math.Clamp(state.Ages[newest] / life, 0, 1);
        }
        return count;
    }
}
