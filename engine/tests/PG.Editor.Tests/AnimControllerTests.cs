using System.Text.Json.Nodes;
using PG.Editor.Core;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Контроллер аниматора и группы состояний на C# — шаг в шаг как у Python (Data/anim_controller.python.json, 16.12).</summary>
public class AnimControllerTests
{
    private static string Here([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetDirectoryName(here)!;

    private static string W(JsonNode? n) => PyJson.Write(n);

    [Fact]
    public void Same_steps_give_the_same_controller_as_python()
    {
        var p = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(Here(), "Data", "anim_controller.python.json")))!;
        int n = 0;
        var before = Document.MakeId;
        Document.MakeId = () => $"id{n++:D10}";
        var file = Path.Combine(Directory.CreateTempSubdirectory("pg-anim").FullName, "a.pgcontroller");
        try
        {
            File.WriteAllText(file, p["raw"]!.ToJsonString());
            var steps = p["steps"]!.AsArray();
            int k = 0;
            void Check(string name, JsonNode? actual)
            {
                Assert.Equal((string?)steps[k]![0], name);
                if (W(steps[k]![1]) != W(actual)) { File.WriteAllText("/tmp/claude-1000/py.json", W(steps[k]![1])); File.WriteAllText("/tmp/claude-1000/cs.json", W(actual)); }
                Assert.True(W(steps[k]![1]) == W(actual), name);
                k++;
            }
            var c = AnimController.Load(file);
            Check("load", c);
            var layer = c["layers"]![0]!.Map();
            (layer, var s) = AnimController.AddState(layer, AnimController.State("Jump", 20, 30, "jump"));
            Check("add state", layer);
            (layer, var t) = AnimController.Connect(layer, "run", s);
            Check("connect", layer);
            layer = AnimController.SetTransition(layer, t, ("exitTime", null), ("duration", 0.5));
            Check("set transition", layer);
            layer = AnimController.SetState(layer, s, ("name", "Leap"), ("speed", 2));
            Check("set state", layer);
            (layer, var g) = AnimGroups.Gather(layer, ["run", s], "", "Moves");
            Check("gather", layer);
            foreach (var (current, views) in p["views"]!.AsObject())
            {
                var actual = new JsonArray([.. layer["transitions"]!.AsArray().Select(tr => AnimGroups.Ends(layer, tr!.Map(), current) is { } e ? (JsonNode)new JsonArray(e.Item1, e.Item2) : null)]);
                Assert.Equal(W(views), W(actual));
            }
            Check("chain", new JsonArray([.. new[] { "run", s, "fall", "idle", g }.Select(key => (JsonNode)new JsonArray([.. AnimGroups.Chain(layer, key).Select(x => (JsonNode)x)]))]));
            layer = AnimGroups.PutInto(layer, "fall", g);
            Check("put fall into moves", layer);
            layer = AnimGroups.Dissolve(layer, g);
            Check("dissolve", layer);
            layer = AnimGroups.Remove(layer, "air");
            Check("remove air", layer);
            layer = AnimController.RemoveState(layer, "idle");
            Check("remove idle", layer);
            c = AnimController.WithLayer(c, 0, layer);
            c = AnimController.AddParameter(AnimController.AddParameter(c, "Float"), "Float");
            Check("add parameters", c);
            c = AnimController.RenameParameter(c, "Speed", "Velocity");
            Check("rename parameter", c);
            c = AnimController.RemoveParameter(c, "Velocity");
            Check("remove parameter", c);
            Check("new condition", AnimController.NewCondition(c));
            Assert.Equal(steps.Count, k);
        }
        finally
        {
            Document.MakeId = before;
            Directory.Delete(Path.GetDirectoryName(file)!, true);
        }
    }
}
