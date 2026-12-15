using System.Globalization;
using System.Numerics;
using PG.Editor.Timeline;
using PG.UIElements;

namespace PG.Editor.Graphs;

/// <summary>
/// Из чего рисуется поле графа: узел, рамка, точка перегиба, провод. Всё — обычные элементы PG UI, поставленные по месту
/// (<see cref="StripShapes"/>): плашки, надписи и линии из повёрнутых плашек. Мышь они не ловят: её слушает само поле.
/// </summary>
public static class GraphShapes
{
    private const float W = GraphLayout.Width;

    /// <summary>Узел целиком: элемент стоит в точке узла на поле, внутри — всё остальное от его угла.</summary>
    public static VisualElement Node(GraphNode node, GraphScene scene)
    {
        var sized = scene.Sizing(node);
        var at = scene.Place(node);
        var holder = StripShapes.Box(new Rect(at.X, at.Y, 0, 0), "gr-holder");
        bool selected = scene.Selection.Contains(node.Id);
        if (node.IsFrame) Frame(holder, sized, selected);
        else if (node.IsReroute) Reroute(holder, selected);
        else Usual(holder, sized, scene, selected);
        return holder;
    }

    private static void Frame(VisualElement holder, GraphNode node, bool selected)
    {
        var body = StripShapes.Box(new Rect(0, 0, node.Width, node.Height), selected ? "gr-frame gr-selected" : "gr-frame");
        body.Node.SetStyle("background-color", node.Color + "28");
        if (!selected) body.Node.SetStyle("border-color", node.Color);
        holder.Add(body);
        holder.Add(StripShapes.Text(new Rect(12, 4, node.Width - 24, 30), node.Title, "gr-frame-title"));
        var corner = new Vector2(node.Width, node.Height);
        var grip = StripShapes.Line(corner - new Vector2(GraphLayout.Corner, 4), corner - new Vector2(4, GraphLayout.Corner), 2, "gr-grip");
        grip.Node.SetStyle("background-color", node.Color);
        holder.Add(grip);
    }

    private static void Reroute(VisualElement holder, bool selected)
    {
        float d = GraphLayout.Dot;
        holder.Add(StripShapes.Box(new Rect(-d, -d, 2 * d, 2 * d), selected ? "gr-reroute gr-selected" : "gr-reroute"));
    }

    private static void Usual(VisualElement holder, GraphNode node, GraphScene scene, bool selected)
    {
        float height = GraphLayout.Size(node).Y;
        var marks = scene.Marks;
        if (marks.Problems.ContainsKey(node.Id)) holder.Add(StripShapes.Box(new Rect(-4, -4, W + 8, height + 8), "gr-problem"));
        if (scene.Glow.TryGetValue(node.Id, out float glow) && glow > 0)
        {
            var ring = StripShapes.Box(new Rect(-3, -3, W + 6, height + 6), "gr-glow");
            ring.Node.SetStyle("opacity", glow.ToString("0.##", CultureInfo.InvariantCulture));
            holder.Add(ring);
        }
        holder.Add(StripShapes.Box(new Rect(0, 0, W, height), selected ? "gr-node gr-selected" : "gr-node"));
        holder.Add(StripShapes.Text(new Rect(12, 0, W - 24, GraphLayout.Head), node.Title, "gr-title"));
        marks.Values.TryGetValue(node.Id, out var values);
        foreach (var spot in GraphLayout.Ports(node)) Port(holder, spot, values);
        float y = GraphLayout.NotesTop(node);
        foreach (var (text, done) in node.Notes)
        {
            holder.Add(StripShapes.Text(new Rect(14, y, W - 28, GraphLayout.Row), text, done ? "gr-note gr-done" : "gr-note"));
            y += GraphLayout.Row;
        }
        if (node.Picture.Length > 0) holder.Add(Preview(node));
        if (marks.Breaks.Contains(node.Id)) holder.Add(StripShapes.Box(new Rect(-9, -9, 14, 14), "gr-break"));
    }

    /// <summary>Кружок цвета своего типа и подпись: у входа слева, у выхода справа; при остановке игры — значение входа.</summary>
    private static void Port(VisualElement holder, PortSpot spot, Dictionary<string, string>? values)
    {
        float r = GraphLayout.Radius;
        if (!spot.Port.Down)
        {
            var name = new Rect(14, spot.At.Y - GraphLayout.Row / 2, W - 28, GraphLayout.Row);
            holder.Add(StripShapes.Text(name, spot.Port.Name, spot.IsInput ? "gr-port" : "gr-port gr-right"));
        }
        holder.Add(StripShapes.Box(new Rect(spot.At.X - r, spot.At.Y - r, 2 * r, 2 * r), "gr-dot", spot.Port.Color));
        if (spot.IsInput && values is not null && values.TryGetValue(spot.Port.Name, out string? value))
            holder.Add(StripShapes.Text(new Rect(spot.At.X + 70, spot.At.Y - 10, W - 76, 20), $"= {value}", "gr-value"));
    }

    private static VisualElement Preview(GraphNode node)
    {
        var place = new Rect((W - GraphLayout.Picture) / 2, GraphLayout.PlainHeight(node), GraphLayout.Picture, GraphLayout.Picture);
        var picture = StripShapes.Place(new Image { source = node.Picture }, place);
        picture.AddToClassList("tl-shape");
        picture.AddToClassList("gr-picture");
        return picture;
    }

    /// <summary>Провод отрезками по кривой; выделенный — толще и цветом акцента. text — значение посередине (игра остановлена).</summary>
    public static VisualElement Wire(Vector2[] points, string color, bool selected, string text = "")
    {
        var holder = StripShapes.Box(new Rect(0, 0, 0, 0), "gr-holder");
        float width = selected ? 4 : 2.5f;
        for (int i = 1; i < points.Length; i++)
        {
            var along = Vector2.Normalize(points[i] - points[i - 1]) * .7f;      // отрезки чуть внахлёст: на изгибе не видно стыков
            var piece = StripShapes.Line(points[i - 1] - along, points[i] + along, width, selected ? "gr-wire gr-wire-selected" : "gr-wire");
            if (!selected) piece.Node.SetStyle("background-color", color);
            holder.Add(piece);
        }
        if (text.Length > 0)
        {
            var middle = points[points.Length / 2];
            holder.Add(StripShapes.Text(new Rect(middle.X - 110, middle.Y - 22, 220, 18), text, "gr-value gr-centre"));
        }
        return holder;
    }
}
