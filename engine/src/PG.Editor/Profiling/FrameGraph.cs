using PG.Editor.Timeline;
using PG.UIElements;

namespace PG.Editor.Profiling;

/// <summary>График кадров: каждый кадр — столбик, чем выше, тем дольше. Линии — 60 и 30 кадров в секунду.</summary>
public sealed class FrameGraph : VisualElement
{
    /// <summary>Столько последних кадров на графике.</summary>
    public const int History = 400;

    private readonly Queue<double> frames = new();

    public FrameGraph()
    {
        AddToClassList("pf-graph");
        RegisterCallback<GeometryChangedEvent>(_ => Redraw());
    }

    /// <summary>Кадры, которые сейчас на графике, от старых к новым.</summary>
    public IReadOnlyCollection<double> Frames => frames;

    public void Add(IEnumerable<double> more)
    {
        foreach (double ms in more)
        {
            frames.Enqueue(ms);
            if (frames.Count > History) frames.Dequeue();
        }
        Redraw();
    }

    /// <summary>Забыть все кадры: игру запустили заново.</summary>
    public void Forget()
    {
        frames.Clear();
        Redraw();
    }

    private void Redraw()
    {
        Clear();
        float wide = layout.width;
        float tall = layout.height;
        if (wide < 2 || tall < 2) return;
        double top = Math.Max(ProfileMath.Bad * 1.2, Math.Min(frames.DefaultIfEmpty(0).Max() * 1.1, 200));
        float step = wide / History;
        int n = 0;
        foreach (double ms in frames)
        {
            float x = wide - (frames.Count - n++) * step;
            float high = (float)(Math.Min(ms, top) / top * tall);
            Add(StripShapes.Box(new Rect(x, tall - high, Math.Max(1, step), high), "pf-bar"));
        }
        foreach (var (ms, name) in ((double, string)[])[(ProfileMath.Good, "60"), (ProfileMath.Bad, "30")])
        {
            float y = (float)(tall - ms / top * tall);
            Add(StripShapes.Box(new Rect(0, y, wide, 1), "pf-line"));
            Add(StripShapes.Text(new Rect(6, y - 16, 60, 14), name, "tl-dim"));
        }
    }
}
