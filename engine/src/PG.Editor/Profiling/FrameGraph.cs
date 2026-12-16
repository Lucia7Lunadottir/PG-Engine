using PG.Editor.Timeline;
using PG.UIElements;

namespace PG.Editor.Profiling;

/// <summary>График кадров: каждый кадр — столбик, чем выше, тем дольше. Линии — 60 и 30 кадров в секунду.</summary>
public sealed class FrameGraph : VisualElement
{
    /// <summary>Столько последних кадров на графике.</summary>
    public const int History = 400;

    private readonly Queue<double> frames = new();
    private readonly Queue<long> owners = new();          // чей отчёт у каждого кадра: номер отчёта

    /// <summary>Выбранный кадр (номер его отчёта) или null — смотрим вживую.</summary>
    public long? Chosen { get; private set; }

    /// <summary>По графику щёлкнули: номер отчёта, в котором этот кадр.</summary>
    public event Action<long>? Picked;

    public FrameGraph()
    {
        AddToClassList("pf-graph");
        RegisterCallback<GeometryChangedEvent>(_ => Redraw());
        RegisterCallback<PointerDownEvent>(e => Pick(e.localPosition.X));
    }

    private void Pick(float x)
    {
        float step = layout.width / History;
        int back = (int)((layout.width - x) / Math.Max(step, 1e-3f));      // сколько кадров от правого края
        if (back < 0 || back >= owners.Count) return;
        Chosen = owners.ElementAt(owners.Count - 1 - back);
        Redraw();
        Picked?.Invoke(Chosen.Value);
    }

    /// <summary>Снова вживую: выбор снят.</summary>
    public void Release()
    {
        Chosen = null;
        Redraw();
    }

    /// <summary>Кадры, которые сейчас на графике, от старых к новым.</summary>
    public IReadOnlyCollection<double> Frames => frames;

    public void Add(IEnumerable<double> more, long owner = 0)
    {
        foreach (double ms in more)
        {
            frames.Enqueue(ms);
            owners.Enqueue(owner);
            if (frames.Count > History)
            {
                frames.Dequeue();
                owners.Dequeue();
            }
        }
        Redraw();
    }

    /// <summary>Забыть все кадры: игру запустили заново.</summary>
    public void Forget()
    {
        frames.Clear();
        owners.Clear();
        Chosen = null;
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
        using var owner = owners.GetEnumerator();
        foreach (double ms in frames)
        {
            owner.MoveNext();
            float x = wide - (frames.Count - n++) * step;
            float high = (float)(Math.Min(ms, top) / top * tall);
            if (Chosen == owner.Current) Add(StripShapes.Box(new Rect(x, 0, Math.Max(1, step), tall), "pf-chosen"));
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
