using System.Numerics;
using PG.UIElements;

namespace PG.Editor.UiCanvas;

/// <summary>
/// Что делают, пока кнопка мыши зажата над холстом. Жест начинается не сразу: пока мышь не ушла на несколько точек,
/// это щелчок (<see cref="Moved"/> = false).
/// </summary>
public abstract class CanvasGesture(CanvasField canvas, Vector2 start)
{
    /// <summary>На сколько точек окна надо сдвинуть мышь, чтобы щелчок стал перетаскиванием.</summary>
    private const float Start = 4;

    /// <summary>Как близко к линии соседа прилипает край (в точках окна).</summary>
    protected const float Reach = 7;

    protected CanvasField Field => canvas;

    /// <summary>Где нажали, в точках холста.</summary>
    protected Vector2 Pressed { get; } = canvas.View.ToField(start);

    /// <summary>Мышь уже сдвинули: это перетаскивание, а не щелчок.</summary>
    protected bool Moved { get; private set; }

    public void Move(Vector2 at, bool ctrl, bool shift)
    {
        if (!Moved && Vector2.Distance(at, start) < Start) return;
        Moved = true;
        Drag(at, Field.View.ToField(at) - Pressed, ctrl, shift);
    }

    /// <summary>Мышь сдвинули: at — в точках окна, way — на сколько от нажатия в точках холста.</summary>
    protected abstract void Drag(Vector2 at, Vector2 way, bool ctrl, bool shift);

    public virtual void Up(Vector2 at)
    {
    }

    protected static float Round(float value) => MathF.Round(value, 2);
}

/// <summary>Средняя кнопка: двигать вид.</summary>
public sealed class PanCanvas(CanvasField canvas, Vector2 start) : CanvasGesture(canvas, start)
{
    private readonly Vector2 pan = canvas.View.Pan;
    private readonly Vector2 from = start;

    protected override void Drag(Vector2 at, Vector2 way, bool ctrl, bool shift)
    {
        Field.View.Pan = pan + at - from;
        Field.ViewChanged();
    }
}

/// <summary>По пустому месту: рамка выделения. Просто щёлкнули — выделение снято (с Ctrl или Shift — остаётся).</summary>
public sealed class BandSelect(CanvasField canvas, Vector2 start, bool more) : CanvasGesture(canvas, start)
{
    private Rect band;

    protected override void Drag(Vector2 at, Vector2 way, bool ctrl, bool shift)
    {
        var end = Pressed + way;
        band = new Rect(Math.Min(Pressed.X, end.X), Math.Min(Pressed.Y, end.Y), MathF.Abs(way.X), MathF.Abs(way.Y));
        Field.Marks.Band = band;
        Field.Repaint();
    }

    public override void Up(Vector2 at)
    {
        Field.Marks.Band = null;
        Field.Pick(Moved ? Field.Scene.Within(band) : [], more);
        Field.Repaint();
    }
}

/// <summary>
/// По элементу: тащить выделенные (края прилипают к соседям; с Ctrl — нет). Не сдвинули — это щелчок по уже выделенному:
/// выделяется следующий под мышью. Элемент группы не двигается, а встаёт в её порядке туда, где отпустили.
/// </summary>
public sealed class MoveElements(CanvasField canvas, Vector2 start, IReadOnlyList<string> under, bool more, bool inside) : CanvasGesture(canvas, start)
{
    private readonly Dictionary<string, Rect> boxes = canvas.Scene.State.Movable.ToDictionary(id => id, id => canvas.Scene.State.Boxes[id]);
    private readonly string merge = canvas.NextDrag();

    protected override void Drag(Vector2 at, Vector2 way, bool ctrl, bool shift)
    {
        if (boxes.Count == 0) return;
        Field.Marks.Guides = [];
        if (!ctrl)
        {
            var first = boxes.Values.First();
            var moved = new Rect(first.x + way.X, first.y + way.Y, first.width, first.height);
            var (x, y, guides) = CanvasSnap.Snap(moved, Field.Scene.Others(boxes.Keys), Reach / Field.View.Zoom);
            way += new Vector2(x, y);
            Field.Marks.Guides = guides;
        }
        Field.Put(boxes.ToDictionary(b => b.Key, b => new Rect(Round(b.Value.x + way.X), Round(b.Value.y + way.Y), b.Value.width, b.Value.height)), merge);
    }

    public override void Up(Vector2 at)
    {
        Field.Marks.Guides = [];
        var state = Field.Scene.State;
        if (!Moved && inside && under.Count > 0) Field.Pick([Following(state.Chosen)], more);
        else if (Moved && boxes.Count == 0 && state.Chosen.Count == 1 && state.Placed.Contains(state.Chosen[0]))
            Field.Reorder(state.Chosen[0], Field.View.ToField(at));
        Field.Repaint();
    }

    /// <summary>Щелчок по выделенному: верхний под мышью, а если выделен он сам — следующий под ним.</summary>
    private string Following(IReadOnlyList<string> chosen)
    {
        int at = chosen.Count == 1 ? under.ToList().IndexOf(chosen[0]) : -1;
        return at < 0 ? under[0] : under[(at + 1) % under.Count];
    }
}

/// <summary>
/// За ручку: растянуть элемент. Край прилипает к соседям (с Ctrl — нет); с Shift угловая ручка держит пропорции.
/// Меньше <see cref="Least"/> точек элемент не становится.
/// </summary>
public sealed class StretchElement(CanvasField canvas, Vector2 start, string id, Vector2 handle) : CanvasGesture(canvas, start)
{
    private const float Least = 2;

    private readonly Rect box = canvas.Scene.State.Boxes[id];
    private readonly string merge = canvas.NextDrag();

    protected override void Drag(Vector2 at, Vector2 way, bool ctrl, bool shift)
    {
        var (left, right) = Pull(box.x, box.xMax, handle.X, way.X);
        var (top, bottom) = Pull(box.y, box.yMax, handle.Y, way.Y);
        Field.Marks.Guides = [];
        if (!ctrl)
        {
            var edge = new Rect(handle.X == 0 ? left : right, handle.Y == 0 ? top : bottom, 0, 0);
            var (x, y, guides) = CanvasSnap.Snap(edge, Field.Scene.Others([id]), Reach / Field.View.Zoom);
            if (handle.X == 0) left += x;
            else if (handle.X == 1) right += x;
            if (handle.Y == 0) top += y;
            else if (handle.Y == 1) bottom += y;
            Field.Marks.Guides = [.. guides.Where(g => (g.Vertical ? handle.X : handle.Y) != .5f)];
        }
        bool corner = handle.X != .5f && handle.Y != .5f;
        if (shift && corner && box.height > 0 && box.width > 0)
        {
            float tall = (right - left) * box.height / box.width;
            if (handle.Y == 1) bottom = top + tall;
            else top = bottom - tall;
        }
        var put = new Rect(Round(left), Round(top), Round(Math.Max(Least, right - left)), Round(Math.Max(Least, bottom - top)));
        Field.Put(new Dictionary<string, Rect> { [id] = put }, merge);
    }

    /// <summary>Край отрезка, за который тянут: начало (0), конец (1) или никакой (0.5).</summary>
    private static (float Low, float High) Pull(float low, float high, float side, float way)
    {
        if (side == 0) return (Math.Min(low + way, high - Least), high);
        if (side == 1) return (low, Math.Max(high + way, low + Least));
        return (low, high);
    }

    public override void Up(Vector2 at)
    {
        Field.Marks.Guides = [];
        Field.Repaint();
    }
}
