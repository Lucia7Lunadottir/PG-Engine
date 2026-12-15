using System.Numerics;
using System.Text.Json;
using PG.Editor.Graphs;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Поле графа на C#: чтение ответа редактора, места кружков, что под мышью, вид (сдвиг и масштаб).</summary>
public sealed class GraphTests
{
    private const string Two = """
        {"version": 3, "file": "A.pgshader", "title": "A.pgshader", "frames": true, "previews": true, "selection": ["c"],
         "nodes": [
           {"id": "c", "type": "Color", "look": "", "x": -320, "y": 0, "title": "Color", "tip": "цвет", "picture": "", "notes": [],
            "inputs": [], "outputs": [["RGB", "vec3", "#eed49f"]]},
           {"id": "s", "type": "Surface", "look": "", "x": 0, "y": 0, "title": "Surface", "tip": "", "picture": "", "notes": [],
            "inputs": [["Color", "vec3", "#eed49f"], ["Alpha", "float", "#8bd5ca"]], "outputs": []},
           {"id": "u", "type": "Update", "look": "", "x": 0, "y": 400, "title": "Update", "tip": "", "picture": "", "notes": [],
            "inputs": [["Particles", "particles", "#ed8796"], ["Force", "vec3", "#eed49f"]], "outputs": [["Particles", "particles", "#ed8796"]]},
           {"id": "f", "type": "Comment", "look": "frame", "x": -400, "y": -80, "title": "Заметка", "tip": "", "picture": "", "notes": [],
            "inputs": [], "outputs": [], "width": 700, "height": 300, "color": "#8aadf4"}],
         "links": [{"id": "w", "from": ["c", "RGB"], "to": ["s", "Color"], "color": "#eed49f", "down": false}]}
        """;

    private static GraphScene Scene()
    {
        var scene = new GraphScene();
        scene.Show(GraphState.Read(JsonDocument.Parse(Two).RootElement));
        return scene;
    }

    [Fact]
    public void State_is_read_as_the_editor_sent_it()
    {
        var state = Scene().State;
        Assert.Equal(3, state.Version);
        Assert.Equal(["c", "s", "u", "f"], state.Nodes.Select(n => n.Id));
        Assert.True(state.Frames && state.Previews == true && state.Selection.Contains("c"));
        Assert.True(state.Node("f")!.IsFrame);
        Assert.Equal(new GraphWire("w", "c", "RGB", "s", "Color", "#eed49f", false), Assert.Single(state.Wires));
    }

    [Fact]
    public void Ports_stand_at_the_sides_and_the_particle_flow_goes_top_to_bottom()
    {
        var update = Scene().State.Node("u")!;
        var spots = GraphLayout.Ports(update).ToDictionary(s => (s.Port.Name, s.IsInput), s => s.At);
        float height = GraphLayout.Size(update).Y;
        Assert.Equal(new Vector2(GraphLayout.Width / 2, 0), spots[("Particles", true)]);         // поток входит сверху
        Assert.Equal(new Vector2(GraphLayout.Width / 2, height), spots[("Particles", false)]);   // и выходит снизу
        Assert.Equal(0, spots[("Force", true)].X);                                               // значение — слева, как было
        Assert.Equal(GraphLayout.Head + GraphLayout.Row + 10, height);                           // поток строк не занимает
    }

    [Fact]
    public void What_is_under_the_mouse()
    {
        var scene = Scene();
        Assert.Equal("c", scene.NodeAt(new Vector2(-300, 20))?.Id);
        Assert.Equal("f", scene.NodeAt(new Vector2(-380, -60))?.Id);                 // рамка — только там, где нет узла
        Assert.Null(scene.NodeAt(new Vector2(900, 900)));
        var port = scene.PortAt(new Vector2(-130, 51));
        Assert.True(port is { Node.Id: "c", Spot.Port.Name: "RGB", Spot.IsInput: false });
        Assert.Equal("w", scene.WireAt(new Vector2(-65, 51))?.Id);                   // посередине провода
        Assert.Null(scene.WireAt(new Vector2(-65, 90)));
        Assert.Equal(["c", "s"], scene.Inside(scene.State.Node("f")!).Select(n => n.Id));        // они едут вместе с рамкой
        Assert.Contains("w", scene.Touched(new PG.UIElements.Rect(-100, 0, 50, 100)));
    }

    [Fact]
    public void Dragged_nodes_and_stretched_frames_are_seen_before_the_editor_answers()
    {
        var scene = Scene();
        scene.Moved["s"] = new Vector2(100, 40);
        Assert.Equal((new Vector2(-130, 51), new Vector2(100, 91)), scene.Ends(scene.State.Wires[0]));
        scene.Sized["f"] = new Vector2(200, 100);
        Assert.Empty(scene.Inside(scene.State.Node("f")!));
    }

    [Fact]
    public void Zoom_keeps_the_point_under_the_mouse()
    {
        var layout = new GraphLayout { Pan = new Vector2(500, 200) };
        var mouse = new Vector2(620, 260);
        var under = layout.ToField(mouse);
        layout.ZoomAt(2, mouse);
        Assert.Equal(1.3225f, layout.Zoom, 3);
        Assert.True(Vector2.Distance(under, layout.ToField(mouse)) < .01f);
        layout.CentreOn(new Vector2(10, 20), new Vector2(800, 600));
        Assert.True(Vector2.Distance(new Vector2(400, 300), layout.ToScreen(new Vector2(10, 20))) < .01f);
        for (int i = 0; i < 50; i++) layout.ZoomAt(-1, mouse);
        Assert.Equal(.1f, layout.Zoom, 3);                                           // мельче не бывает
    }
}
