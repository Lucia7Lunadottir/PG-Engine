using System.Numerics;
using PG.UIElements;

namespace PG.Editor.Graphs;

/// <summary>
/// Рисует поле графа на общем листе полей узлов (<see cref="NodeSheet"/>): рамки, провода, узлы, то, что тянут мышью.
/// Узел, который тащат, не перерисовывается весь: его элемент просто переезжает, а его провода рисуются заново.
/// </summary>
public sealed class GraphPainter
{
    private readonly VisualElement frames = NodeSheet.Layer();
    private readonly VisualElement wires = NodeSheet.Layer();
    private readonly VisualElement nodes = NodeSheet.Layer();
    private readonly VisualElement over = NodeSheet.Layer();
    private readonly Dictionary<string, VisualElement> nodeViews = [];
    private readonly Dictionary<string, VisualElement> wireViews = [];

    /// <summary>Слои снизу вверх: рамки, провода, узлы, то, что тянут мышью.</summary>
    public GraphPainter(GraphLayout layout, VisualElement field) => Sheet = new NodeSheet(layout, field, frames, wires, nodes, over);

    /// <summary>Лист поля: сдвиг, масштаб, рамка выделения.</summary>
    public NodeSheet Sheet { get; }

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
            NodeSheet.Put(view, scene.Place(node));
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
}
