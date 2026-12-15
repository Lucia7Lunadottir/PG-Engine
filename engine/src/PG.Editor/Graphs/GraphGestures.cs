using System.Numerics;
using PG.UIElements;

namespace PG.Editor.Graphs;

/// <summary>Что делают мышью, пока кнопка зажата. Поле создаёт жест при нажатии и зовёт его до отпускания.</summary>
public abstract class GraphGesture(GraphField field)
{
    protected GraphField Field { get; } = field;

    /// <summary>Мышь сдвинулась: at — точка окна.</summary>
    public abstract void Move(Vector2 at);

    /// <summary>Кнопку отпустили.</summary>
    public virtual void Up(Vector2 at) { }
}

/// <summary>Средняя кнопка: двигают вид.</summary>
public sealed class PanView(GraphField field, Vector2 from) : GraphGesture(field)
{
    private Vector2 last = from;

    public override void Move(Vector2 at)
    {
        Field.Layout.Pan += at - last;
        last = at;
        Field.Painter.View();
    }

    public override void Up(Vector2 at) => Field.TellView();
}

/// <summary>Тащат узлы: выделенные, а с рамкой — и те, что целиком в ней. Отпустили — редактор записывает новые места одной отменой.</summary>
public sealed class MoveNodes : GraphGesture
{
    private readonly Vector2 grab;
    private readonly Dictionary<string, Vector2> start = [];

    public MoveNodes(GraphField field, Vector2 from) : base(field)
    {
        grab = field.Layout.ToField(from);
        var scene = field.Scene;
        foreach (var node in scene.State.Nodes.Where(n => scene.Selection.Contains(n.Id)))
        {
            start[node.Id] = scene.Place(node);
            if (!node.IsFrame) continue;
            foreach (var inside in scene.Inside(node)) start.TryAdd(inside.Id, scene.Place(inside));
        }
    }

    public override void Move(Vector2 at)
    {
        var shift = Field.Layout.ToField(at) - grab;
        shift = new Vector2(MathF.Round(shift.X), MathF.Round(shift.Y));       // целые точки поля: в файле графа — ровные числа
        foreach (var (id, was) in start) Field.Scene.Moved[id] = was + shift;
        Field.Painter.Moved(start.Keys, Field.Scene);
    }

    public override void Up(Vector2 at)
    {
        var scene = Field.Scene;
        var places = start.Keys.Where(id => scene.Moved.TryGetValue(id, out var now) && now != start[id]).ToDictionary(id => id, id => scene.Moved[id]);
        if (places.Count > 0) Field.TellMoved(places);
    }
}

/// <summary>Тянут рамку за нижний правый угол: меняется её размер.</summary>
public sealed class ResizeFrame(GraphField field, GraphNode frame) : GraphGesture(field)
{
    public override void Move(Vector2 at)
    {
        var corner = Field.Layout.ToField(at) - Field.Scene.Place(frame);
        Field.Scene.Sized[frame.Id] = new Vector2(Math.Max(120, corner.X), Math.Max(80, corner.Y));
        Field.Painter.Redraw(frame.Id, Field.Scene);
    }

    public override void Up(Vector2 at)
    {
        if (Field.Scene.Sized.TryGetValue(frame.Id, out var size)) Field.TellResized(frame.Id, size);
    }
}

/// <summary>
/// Тянут провод из кружка. Отпустили над подходящим кружком другого узла — соединить; над пустым местом — поиск узлов,
/// к которым этот провод подойдёт.
/// </summary>
public sealed class PullWire(GraphField field, GraphNode node, PortSpot spot) : GraphGesture(field)
{
    public override void Move(Vector2 at)
    {
        var mouse = Field.Layout.ToField(at);
        var own = Field.Scene.Place(node) + spot.At;
        var points = spot.IsInput ? GraphLayout.Curve(mouse, own, spot.Port.Down) : GraphLayout.Curve(own, mouse, spot.Port.Down);
        Field.Painter.Pull(points, spot.Port.Color);
    }

    public override void Up(Vector2 at)
    {
        Field.Painter.Pull(null);
        var scene = Field.Scene;
        var onField = Field.Layout.ToField(at);
        if (scene.PortAt(onField) is { } hit && hit.Node.Id != node.Id && hit.Spot.IsInput != spot.IsInput)
        {
            if (spot.IsInput) Field.TellConnected(hit.Node.Id, hit.Spot.Port.Name, node.Id, spot.Port.Name);
            else Field.TellConnected(node.Id, spot.Port.Name, hit.Node.Id, hit.Spot.Port.Name);
            return;
        }
        if (scene.NodeAt(onField) is null or { IsFrame: true }) Field.AskSearch(at, new WireEnd(node.Id, spot.Port.Name, spot.Port.Kind, spot.IsInput));
    }
}

/// <summary>Рамка выделения по пустому месту: всё, что она задела. С Ctrl — добавить к уже выделенному.</summary>
public sealed class BandSelect(GraphField field, Vector2 from, bool add) : GraphGesture(field)
{
    private readonly HashSet<string> before = add ? [.. field.Scene.Selection] : [];

    private Rect Box(Vector2 at) => new(Math.Min(from.X, at.X), Math.Min(from.Y, at.Y), MathF.Abs(at.X - from.X), MathF.Abs(at.Y - from.Y));

    public override void Move(Vector2 at) => Field.Painter.Band(Box(at));

    public override void Up(Vector2 at)
    {
        Field.Painter.Band(null);
        var box = Box(at);
        var (a, b) = (Field.Layout.ToField(new Vector2(box.x, box.y)), Field.Layout.ToField(new Vector2(box.x + box.width, box.y + box.height)));
        var chosen = new HashSet<string>(before);
        if (box.width > 3 || box.height > 3) chosen.UnionWith(Field.Scene.Touched(new Rect(a.X, a.Y, b.X - a.X, b.Y - a.Y)));
        Field.Select(chosen, false);
    }
}
