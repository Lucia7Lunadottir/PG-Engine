using System.Text.Json;
using Xunit;

namespace PG.Game.Tests;

/// <summary>Вид графа для проверки: как диалог из docs/GRAPHS.md.</summary>
[GraphKind("Проба")]
public sealed class ProbeGraph : NodeGraph
{
    [Node("Начало")]
    public sealed class Start : GraphNode
    {
        [Output] public Flow Next;
    }

    [Node("Реплика")]
    public sealed class Line : GraphNode
    {
        [Input] public Flow In;
        [Output] public Flow Next;
        public string Text = "";
        public float Wait = 1;
    }

    [Node("Группа", Look = "group")]
    public sealed class Group : GraphNode
    {
    }
}

/// <summary>Вид со слоями и полями графа: как «Аниматор» (слои, параметры).</summary>
[GraphKind("Слои")]
public sealed class LayeredGraph : NodeGraph
{
    public float Speed = 1;

    public sealed class Layer : GraphLayer
    {
        public float Weight = 1;
    }

    [Node("Шаг")]
    public sealed class Step : GraphNode
    {
    }
}

/// <summary>Её 19.12: «единый API, чтобы разработчик или я могла сама делать собственные графы» — чтение файла графа.</summary>
public class GraphTests
{
    private const string File = """
        {"format": 1, "kind": "ProbeGraph", "nodes": {
          "b": {"type": "Line", "x": 300, "y": 0, "values": {"Text": "Пока", "Wait": 2.5}},
          "a": {"type": "Line", "x": 100, "y": 0, "values": {"Text": "Привет"}},
          "s": {"type": "Start", "x": 0, "y": 0},
          "gone": {"type": "Removed", "x": 0, "y": 0},
          "l1": {"type": "link", "from": ["s", "Next"], "to": ["a", "In"]},
          "l2": {"type": "link", "from": ["a", "Next"], "to": ["b", "In"]},
          "l3": {"type": "link", "from": ["b", "Next"], "to": ["a", "In"]},
          "l4": {"type": "link", "from": ["gone", "Next"], "to": ["a", "In"]},
          "l5": {"type": "link", "from": [1, 2], "to": ["a", "In"]}
        }}
        """;

    private static ProbeGraph Read(string text) => NodeGraph.Read<ProbeGraph>("Probe.pgprobegraph", JsonDocument.Parse(text).RootElement);

    [Fact]
    public void ReadsNodesValuesAndWires()
    {
        var graph = Read(File);
        Assert.Equal(3, graph.Nodes.Count);                                 // «Removed» — класса нет: пропущен
        Assert.Equal(3, graph.Wires.Count);                                 // провод к пропущенному и испорченный — тоже
        var first = Assert.IsType<ProbeGraph.Line>(graph.First<ProbeGraph.Start>()!.Follow(nameof(ProbeGraph.Start.Next)));
        Assert.Equal(("Привет", 1f), (first.Text, first.Wait));             // нет значения в файле — значение из класса
        var second = Assert.IsType<ProbeGraph.Line>(first.Follow(nameof(ProbeGraph.Line.Next)));
        Assert.Equal(("Пока", 2.5f), (second.Text, second.Wait));
        Assert.Same(first, second.Follow(nameof(ProbeGraph.Line.Next)));    // круг: диалог вернулся к реплике
        Assert.Equal(["a", "b"], graph.All<ProbeGraph.Line>().Select(line => line.Id));     // слева направо
        Assert.Equal(2, graph.Wires.Count(wire => wire.To == first));       // во вход — несколько проводов
        Assert.Equal((graph.Find("s")!, "Next"), graph.Source(first, "In"));  // первый провод во вход — от «Начала»
        Assert.Null(second.Follow("Missing"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"nodes": []}""")]
    [InlineData("""{"nodes": {"x": 5}}""")]
    public void BrokenFileGivesEmptyGraph(string text)
    {
        var graph = Read(text.Length == 0 ? "null" : text);
        Assert.Empty(graph.Nodes);
        Assert.Null(graph.First<ProbeGraph.Start>());
    }

    [Fact]
    public void KindFileAndNodeKinds()
    {
        Assert.Equal("pgprobegraph", GraphKinds.FileOf(typeof(ProbeGraph)));
        Assert.True(GraphKinds.IsKind(typeof(ProbeGraph)));
        Assert.False(GraphKinds.IsKind(typeof(ProbeGraph.Line)));
        Assert.Equal(["Group", "Line", "Start"], NodeGraph.NodeKinds(typeof(ProbeGraph)).Keys.Order());
    }

    [Fact]
    public void GroupsAreNestedGraphs()
    {
        var graph = Read("""
            {"format": 1, "kind": "ProbeGraph", "nodes": {
              "g": {"type": "Group", "x": 0, "y": 0},
              "inner": {"type": "Group", "x": 0, "y": 0, "group": "g"},
              "a": {"type": "Line", "x": 10, "y": 0, "group": "g"},
              "b": {"type": "Line", "x": 20, "y": 0, "group": "inner"},
              "s": {"type": "Start", "x": 0, "y": 0},
              "l": {"type": "link", "from": ["s", "Next"], "to": ["b", "In"]}
            }}
            """);
        var group = graph.Find("g")!;
        Assert.Null(graph.Find("s")!.InGroup);
        Assert.Equal(["inner", "a"], graph.Inside(group).Select(node => node.Id));
        Assert.Equal("inner", graph.Find("b")!.InGroup!.Id);
        Assert.Equal(["g", "s"], graph.Inside(null).Select(node => node.Id).Order());
        Assert.Equal("b", graph.Find("s")!.Follow("Next")!.Id);             // провод через границу группы — к настоящему узлу
    }

    [Fact]
    public void LayersAndGraphFields()
    {
        var graph = NodeGraph.Read<LayeredGraph>("L.pglayeredgraph", JsonDocument.Parse("""
            {"format": 1, "kind": "LayeredGraph", "values": {"Speed": 2.5},
             "layers": [{"id": "base", "name": "Base Layer", "values": {}}, {"id": "arms", "name": "Руки", "values": {"Weight": 0.5}}],
             "nodes": {"a": {"type": "Step", "x": 0, "y": 0, "layer": "arms"}, "b": {"type": "Step", "x": 0, "y": 0, "layer": "base"},
                       "c": {"type": "Step", "x": 9, "y": 0, "layer": "arms"}}}
            """).RootElement);
        Assert.Equal(2.5f, graph.Speed);
        Assert.Equal(["Base Layer", "Руки"], graph.Layers.Select(layer => layer.Name));
        Assert.Equal([1f, .5f], graph.Layers.Select(layer => layer.As<LayeredGraph.Layer>().Weight));
        Assert.Equal(["a", "c"], graph.Layers[1].Nodes.Select(node => node.Id));
        Assert.Equal("base", graph.Find("b")!.Layer!.Id);
        Assert.Empty(NodeGraph.Read<ProbeGraph>("P.pgprobegraph", JsonDocument.Parse("""{"nodes": {}}""").RootElement).Layers);
    }
}
