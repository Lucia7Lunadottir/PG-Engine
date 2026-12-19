using System.Numerics;

namespace PG.Editor.Graphs;

/// <summary>Тянут рамку за нижний правый угол: меняется её размер.</summary>
public sealed class ResizeFrame(GraphField graph, GraphNode frame) : NodeGesture(graph)
{
    public override void Move(Vector2 at)
    {
        var corner = Field.Layout.ToField(at) - graph.Scene.Place(frame);
        graph.Scene.Sized[frame.Id] = new Vector2(Math.Max(120, corner.X), Math.Max(80, corner.Y));
        graph.Painter.Redraw(frame.Id, graph.Scene);
    }

    public override void Up(Vector2 at)
    {
        if (graph.Scene.Sized.TryGetValue(frame.Id, out var size)) graph.TellResized(frame.Id, size);
    }
}

/// <summary>
/// Тянут провод из кружка. Отпустили над подходящим кружком другого узла — соединить; над пустым местом — поиск узлов,
/// к которым этот провод подойдёт.
/// </summary>
public sealed class PullWire(GraphField graph, GraphNode node, PortSpot spot) : NodeGesture(graph)
{
    public override void Move(Vector2 at)
    {
        var mouse = Field.Layout.ToField(at);
        var own = graph.Scene.Place(node) + spot.At;
        var points = spot.IsInput ? GraphLayout.Curve(mouse, own, spot.Port.Down) : GraphLayout.Curve(own, mouse, spot.Port.Down);
        graph.Painter.Pull(points, spot.Port.Color);
    }

    public override void Up(Vector2 at)
    {
        graph.Painter.Pull(null);
        var scene = graph.Scene;
        var onField = Field.Layout.ToField(at);
        if (scene.PortAt(onField) is { } hit && hit.Node.Id != node.Id && hit.Spot.IsInput != spot.IsInput)
        {
            if (spot.IsInput) graph.TellConnected(hit.Node.Id, hit.Spot.Port.Name, node.Id, spot.Port.Name);
            else graph.TellConnected(node.Id, spot.Port.Name, hit.Node.Id, hit.Spot.Port.Name);
            return;
        }
        if (scene.NodeAt(onField) is null or { IsFrame: true }) graph.AskSearch(at, new WireEnd(node.Id, spot.Port.Name, spot.Port.Kind, spot.IsInput));
    }
}
