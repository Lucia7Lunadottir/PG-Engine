using System.Text.Json;
using PG.Core;
using Xunit;

namespace PG.Core.Tests;

/// <summary>Одно чтение файла графа для всех графов (её 19.12: «единое API»): узлы, провода, рамки и перегибы.</summary>
public class GraphFileTests
{
    private static JsonElement Nodes(string json) => JsonDocument.Parse(json).RootElement;

    private const string WithBends = """
        {
          "a": {"type": "Time", "x": 0, "y": 0, "values": {}},
          "r1": {"type": "Reroute", "x": 1, "y": 0, "values": {}},
          "r2": {"type": "Reroute", "x": 2, "y": 0, "values": {}},
          "c": {"type": "Comment", "x": 0, "y": 5, "values": {"Text": "только для глаз"}},
          "b": {"type": "Sine", "x": 3, "y": 0, "values": {"X": 2}},
          "lost": {"type": "Reroute", "x": 4, "y": 0, "values": {}},
          "d": {"type": "Abs", "x": 5, "y": 0, "values": {}},
          "w1": {"type": "link", "from": ["a", "Time"], "to": ["r1", "In"]},
          "w2": {"type": "link", "from": ["r1", "Out"], "to": ["r2", "In"]},
          "w3": {"type": "link", "from": ["r2", "Out"], "to": ["b", "X"]},
          "w4": {"type": "link", "from": ["lost", "Out"], "to": ["d", "X"]},
          "broken": {"type": "link", "from": ["a"], "to": ["b", "X"]}
        }
        """;

    [Fact]
    public void ReadsNodesAndWiresInFileOrder()
    {
        var file = GraphFile.Read(Nodes(WithBends));
        Assert.Equal(["a", "r1", "r2", "c", "b", "lost", "d"], file.Nodes.Select(node => node.Id));
        Assert.Equal(4, file.Wires.Count);                                   // испорченный провод пропущен
        Assert.Equal(2f, file.Nodes.Single(node => node.Id == "b").Values.Float("X", 0));
    }

    [Fact]
    public void FramesAndBendsAreOnlyForTheEyes()
    {
        var plain = GraphFile.Read(Nodes(WithBends)).WithoutLooks();
        Assert.Equal(["a", "b", "d"], plain.Nodes.Select(node => node.Id));
        var wire = Assert.Single(plain.Wires);                               // провод из перегиба, к которому ничего не пришло, — пропал
        Assert.Equal(("w3", "a", "Time", "b", "X"), (wire.Id, wire.FromNode, wire.Output, wire.ToNode, wire.Input));        // через два перегиба — прямо от источника
    }

    [Fact]
    public void NotAnObjectIsAnEmptyGraph()
    {
        var file = GraphFile.Read(Nodes("[1, 2]"));
        Assert.Empty(file.Nodes);
        Assert.Empty(file.Wires);
    }
}
