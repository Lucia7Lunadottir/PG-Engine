using System.Numerics;
using PG.UIElements;

namespace PG.Editor.Graphs;

/// <summary>
/// Поле графа, каким оно выглядит прямо сейчас: то, что прислал редактор (State, Marks), плюс то, чего он ещё не знает, —
/// узлы, которые сейчас тащат (Moved), рамка, которую растягивают (Sized), выделение до ответа редактора и вспышки.
/// Здесь же ответы на «что под мышью».
/// </summary>
public sealed class GraphScene
{
    public GraphState State { get; private set; } = GraphState.Empty;
    public GraphMarks Marks { get; set; } = GraphMarks.Empty;

    /// <summary>Что выделено: узлы и провода.</summary>
    public HashSet<string> Selection { get; private set; } = [];

    /// <summary>Узлы, которые сейчас тащат: где они на поле, пока редактор не записал.</summary>
    public Dictionary<string, Vector2> Moved { get; } = [];

    /// <summary>Рамки, которые сейчас растягивают: их размер.</summary>
    public Dictionary<string, Vector2> Sized { get; } = [];

    /// <summary>Узлы, сработавшие в игре: яркость вспышки от 1 до 0.</summary>
    public Dictionary<string, float> Glow { get; } = [];

    /// <summary>Редактор прислал поле заново: выделение — его, недотащенное забыто.</summary>
    public void Show(GraphState state)
    {
        State = state;
        Selection = [.. state.Selection];
        Moved.Clear();
        Sized.Clear();
    }

    public Vector2 Place(GraphNode node) => Moved.TryGetValue(node.Id, out var at) ? at : new Vector2(node.X, node.Y);

    /// <summary>Узел с размером, какой он сейчас (рамку могли растянуть).</summary>
    public GraphNode Sizing(GraphNode node) => Sized.TryGetValue(node.Id, out var size) ? node with { Width = size.X, Height = size.Y } : node;

    public Rect Box(GraphNode node) => GraphLayout.Box(Sizing(node), Place(node));

    /// <summary>Узел под точкой поля: обычные узлы — раньше рамок (рамка лежит под ними), поздние — раньше ранних.</summary>
    public GraphNode? NodeAt(Vector2 at)
    {
        var grown = new Vector2(GraphLayout.Radius + 2);
        GraphNode? frame = null;
        foreach (var node in State.Nodes.Reverse())
        {
            var box = Box(node);
            var roomy = new Rect(box.x - grown.X, box.y - grown.Y, box.width + 2 * grown.X, box.height + 2 * grown.Y);
            if (!(node.IsFrame ? box : roomy).Contains(at)) continue;
            if (!node.IsFrame) return node;
            frame ??= node;
        }
        return frame;
    }

    /// <summary>Кружок под точкой поля: чей и какой; null — мимо кружков.</summary>
    public (GraphNode Node, PortSpot Spot)? PortAt(Vector2 at)
    {
        foreach (var node in State.Nodes.Reverse())
        {
            var origin = Place(node);
            if (GraphLayout.PortAt(node, at - origin) is { } spot) return (node, spot);
        }
        return null;
    }

    /// <summary>Концы провода на поле; null — одного из кружков нет.</summary>
    public (Vector2 From, Vector2 To)? Ends(GraphWire wire)
    {
        var (a, b) = (State.Node(wire.From), State.Node(wire.To));
        if (a is null || b is null) return null;
        var from = GraphLayout.PortPoint(Sizing(a), Place(a), wire.Out, false);
        var to = GraphLayout.PortPoint(Sizing(b), Place(b), wire.In, true);
        return from is { } f && to is { } t ? (f, t) : null;
    }

    /// <summary>Провод под точкой поля: ближе 7 точек к его линии.</summary>
    public GraphWire? WireAt(Vector2 at)
    {
        foreach (var wire in State.Wires)
        {
            if (Ends(wire) is not { } ends) continue;
            var points = GraphLayout.Curve(ends.From, ends.To, wire.Down);
            for (int i = 1; i < points.Length; i++)
                if (Away(at, points[i - 1], points[i]) < 7) return wire;
        }
        return null;
    }

    private static float Away(Vector2 p, Vector2 a, Vector2 b)
    {
        var along = b - a;
        float length = along.LengthSquared();
        float t = length < 1e-6f ? 0 : Math.Clamp(Vector2.Dot(p - a, along) / length, 0, 1);
        return Vector2.Distance(p, a + along * t);
    }

    /// <summary>Узлы, которые целиком внутри рамки, — они едут вместе с ней.</summary>
    public IEnumerable<GraphNode> Inside(GraphNode frame)
    {
        var area = Box(frame);
        foreach (var node in State.Nodes)
        {
            if (node.Id == frame.Id || node.IsFrame) continue;
            var box = Box(node);
            bool inside = box.x >= area.x && box.y >= area.y && box.x + box.width <= area.x + area.width && box.y + box.height <= area.y + area.height;
            if (inside) yield return node;
        }
    }

    /// <summary>Узлы и провода, задетые прямоугольником на поле (выделение рамкой).</summary>
    public IEnumerable<string> Touched(Rect band)
    {
        foreach (var node in State.Nodes)
        {
            var box = Box(node);
            bool apart = box.x > band.x + band.width || box.x + box.width < band.x || box.y > band.y + band.height || box.y + box.height < band.y;
            if (!apart) yield return node.Id;
        }
        foreach (var wire in State.Wires)
            if (Ends(wire) is { } ends && GraphLayout.Curve(ends.From, ends.To, wire.Down).Any(band.Contains)) yield return wire.Id;
    }
}
