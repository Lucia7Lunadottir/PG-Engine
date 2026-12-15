using System.Globalization;
using System.Numerics;
using PG.Editor.Timeline;
using PG.UIElements;

namespace PG.Editor.Graphs;

/// <summary>
/// Рисует поле графа. Всё лежит в одном элементе-листе, который сдвигается и увеличивается целиком (transform): двигать вид
/// и крутить колесо — не перерисовывая узлы. Слои снизу вверх: рамки, провода, узлы, то, что тянут мышью.
/// Узел, который тащат, не перерисовывается весь: его элемент просто переезжает, а его провода рисуются заново.
/// </summary>
public sealed class GraphPainter
{
    private readonly GraphLayout layout;
    private readonly VisualElement sheet = Layer();
    private readonly VisualElement frames = Layer();
    private readonly VisualElement wires = Layer();
    private readonly VisualElement nodes = Layer();
    private readonly VisualElement over = Layer();
    private readonly VisualElement band = StripShapes.Box(new Rect(0, 0, 0, 0), "gr-band");
    private readonly Dictionary<string, VisualElement> nodeViews = [];
    private readonly Dictionary<string, VisualElement> wireViews = [];

    public GraphPainter(GraphLayout layout, VisualElement field)
    {
        this.layout = layout;
        foreach (var layer in new[] { frames, wires, nodes, over }) sheet.Add(layer);
        field.Add(sheet);
        field.Add(band);                    // рамка выделения — в точках окна, поверх листа
        band.style.display = DisplayStyle.None;
        View();
    }

    private static VisualElement Layer() => StripShapes.Box(new Rect(0, 0, 0, 0), "gr-holder");

    private static string N(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>Вид сдвинули или увеличили: лист переезжает целиком.</summary>
    public void View() => sheet.Node.SetStyle("transform", $"translate({N(layout.Pan.X)}px, {N(layout.Pan.Y)}px) scale({N(layout.Zoom)})");

    /// <summary>Нарисовать всё поле заново.</summary>
    public void Paint(GraphScene scene)
    {
        foreach (var layer in new[] { frames, wires, nodes }) layer.Clear();
        nodeViews.Clear();
        wireViews.Clear();
        foreach (var node in scene.State.Nodes) PutNode(node, scene);
        foreach (var wire in scene.State.Wires) PutWire(wire, scene);
    }

    private void PutNode(GraphNode node, GraphScene scene)
    {
        var view = GraphShapes.Node(node, scene);
        nodeViews[node.Id] = view;
        (node.IsFrame ? frames : nodes).Add(view);
    }

    private void PutWire(GraphWire wire, GraphScene scene)
    {
        if (scene.Ends(wire) is not { } ends) return;
        scene.Marks.Wires.TryGetValue(wire.Id, out string? value);
        var points = GraphLayout.Curve(ends.From, ends.To, wire.Down);
        var view = GraphShapes.Wire(points, wire.Color, scene.Selection.Contains(wire.Id), value ?? "");
        wireViews[wire.Id] = view;
        wires.Add(view);
    }

    /// <summary>Узлы переехали (их тащат): подвинуть их элементы и перерисовать провода, которые к ним идут.</summary>
    public void Moved(IReadOnlyCollection<string> ids, GraphScene scene)
    {
        foreach (string id in ids)
        {
            if (scene.State.Node(id) is not { } node || !nodeViews.TryGetValue(id, out var view)) continue;
            var at = scene.Place(node);
            view.Node.SetStyle("left", N(at.X) + "px");
            view.Node.SetStyle("top", N(at.Y) + "px");
        }
        foreach (var wire in scene.State.Wires.Where(w => ids.Contains(w.From) || ids.Contains(w.To)))
        {
            if (wireViews.Remove(wire.Id, out var old)) wires.Remove(old);
            PutWire(wire, scene);
        }
    }

    /// <summary>Один узел выглядит иначе (растянули рамку, вспышка гаснет): перерисовать только его.</summary>
    public void Redraw(string id, GraphScene scene)
    {
        if (scene.State.Node(id) is not { } node) return;
        if (nodeViews.Remove(id, out var old)) old.RemoveFromHierarchy();
        PutNode(node, scene);
    }

    /// <summary>Провод, который тянут за мышью; null — убрать.</summary>
    public void Pull(Vector2[]? points, string color = "")
    {
        over.Clear();
        if (points is not null) over.Add(GraphShapes.Wire(points, color, false));
    }

    /// <summary>Рамка выделения в точках окна; null — убрать.</summary>
    public void Band(Rect? box)
    {
        band.style.display = box is null ? DisplayStyle.None : DisplayStyle.Flex;
        if (box is { } b) StripShapes.Place(band, b);
    }
}
