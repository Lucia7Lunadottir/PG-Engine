using System.Numerics;
using PG.UIElements;

namespace PG.Editor.Graphs;

/// <summary>Что делают мышью на поле узлов, пока кнопка зажата. Поле создаёт жест при нажатии и зовёт его до отпускания.</summary>
public abstract class NodeGesture(NodeField field)
{
    protected NodeField Field { get; } = field;

    /// <summary>Мышь сдвинулась: at — точка окна.</summary>
    public abstract void Move(Vector2 at);

    /// <summary>Кнопку отпустили.</summary>
    public virtual void Up(Vector2 at) { }
}

/// <summary>Средняя кнопка: двигают вид.</summary>
public sealed class PanNodes(NodeField field, Vector2 from) : NodeGesture(field)
{
    private Vector2 last = from;

    public override void Move(Vector2 at)
    {
        Field.Layout.Pan += at - last;
        last = at;
        Field.Sheet.View();
    }

    public override void Up(Vector2 at) => Field.Panned();
}

/// <summary>Тащат выделенное. Отпустили — поле решает, что записать (редактор пишет новые места одной отменой).</summary>
public sealed class DragNodes : NodeGesture
{
    private readonly Vector2 grab;
    private readonly Dictionary<string, Vector2> start;

    public DragNodes(NodeField field, Vector2 from) : base(field)
    {
        grab = field.Layout.ToField(from);
        start = field.DragStart();
    }

    public override void Move(Vector2 at)
    {
        var shift = Field.Layout.ToField(at) - grab;
        shift = new Vector2(MathF.Round(shift.X), MathF.Round(shift.Y));       // целые точки поля: в файле — ровные числа
        foreach (var (id, was) in start)
            Field.Dragged[id] = was + shift;
        Field.ShowDragged(start.Keys);
    }

    public override void Up(Vector2 at) => Field.Dropped(start);
}

/// <summary>Рамка выделения по пустому месту: всё, что она задела. С Ctrl — добавить к уже выделенному.</summary>
public sealed class BandNodes(NodeField field, Vector2 from, bool add) : NodeGesture(field)
{
    private readonly HashSet<string> before = add ? [.. field.Chosen] : [];

    private Rect Box(Vector2 at) => new(Math.Min(from.X, at.X), Math.Min(from.Y, at.Y), MathF.Abs(at.X - from.X), MathF.Abs(at.Y - from.Y));

    public override void Move(Vector2 at) => Field.Sheet.Band(Box(at));

    public override void Up(Vector2 at)
    {
        Field.Sheet.Band(null);
        var box = Box(at);
        var corner = Field.Layout.ToField(new Vector2(box.x, box.y));
        var farCorner = Field.Layout.ToField(new Vector2(box.x + box.width, box.y + box.height));
        var chosen = new HashSet<string>(before);
        bool dragged = box.width > 3 || box.height > 3;                         // просто щелчок по пустому — снять выделение
        if (dragged) chosen.UnionWith(Field.Touched(new Rect(corner.X, corner.Y, farCorner.X - corner.X, farCorner.Y - corner.Y)));
        Field.ChooseBand(chosen);
    }
}

/// <summary>Геометрия, общая для всех полей узлов.</summary>
public static class NodeGeometry
{
    /// <summary>Расстояние от точки до отрезка.</summary>
    public static float Away(Vector2 point, Vector2 start, Vector2 end)
    {
        var along = end - start;
        float length = along.LengthSquared();
        float part = length < 1e-6f ? 0 : Math.Clamp(Vector2.Dot(point - start, along) / length, 0, 1);
        return Vector2.Distance(point, start + along * part);
    }

    /// <summary>Прямоугольники задевают друг друга.</summary>
    public static bool Overlap(Rect one, Rect other)
    {
        bool apart = one.x > other.x + other.width || one.x + one.width < other.x || one.y > other.y + other.height || one.y + one.height < other.y;
        return !apart;
    }
}
