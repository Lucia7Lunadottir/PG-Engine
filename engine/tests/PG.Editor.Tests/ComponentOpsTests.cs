using System.Text.Json.Nodes;
using PG.Editor.Core;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Операции с компонентами на C# — шаг в шаг как у Python-редактора (Data/component_ops.python.json, 16.12).</summary>
public class ComponentOpsTests
{
    private static string Here([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetDirectoryName(here)!;

    [Fact]
    public void Same_steps_give_the_same_scene_as_python()
    {
        var python = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(Here(), "Data", "component_ops.python.json")))!;
        var rules = new SchemaRules(Path.GetFullPath(Path.Combine(Here(), "../../../editor/pg_editor/data/generated")));
        var doc = new Document(rules);
        doc.Reset(new Dictionary<string, JsonObject> { ["scene"] = (JsonObject)python["scene"]!.DeepClone() });
        var ids = python["ids"]!.AsArray().Select(i => (string)i!).ToArray();
        var (a, b, c) = (ids[0], ids[1], ids[2]);
        JsonNode? extra = null;
        var steps = new List<(string, Action)>
        {
            ("add RigidBody a b", () => ComponentOps.Add(doc, rules, [a, b], "RigidBody")),
            ("add hero c with needs", () => ComponentOps.Add(doc, rules, [c], "ThirdPersonMovement")),
            ("switch RigidBody off a b", () => ComponentOps.Switch(doc, [a, b], "RigidBody", false)),
            ("switch Light off a", () => ComponentOps.Switch(doc, [a], "Light", false)),
            ("switch RigidBody on a", () => ComponentOps.Switch(doc, [a], "RigidBody", true)),
            ("Transform never off", () => ComponentOps.Switch(doc, [a], "Transform", false)),
            ("remove RigidBody a", () => ComponentOps.Remove(doc, [a], "RigidBody")),
            ("write Light a", () => ComponentOps.Write(doc, [a], "Light", new JsonObject { ["Intensity"] = 4.5, ["Color"] = "#ff0000" })),
            ("reset Light a", () => ComponentOps.Reset(doc, rules, [a], "Light")),
            ("move hero up c", () => ComponentOps.Move(doc, [c], "ThirdPersonMovement", -1)),
            ("Transform stays first", () => ComponentOps.Move(doc, [c], "Transform", 1)),
            ("from text", () =>
            {
                var text = ComponentOps.ToText((JsonObject)doc.Data["scene"][b]!, "MeshRenderer");
                extra = new JsonArray(text, ComponentOps.FromText(rules, text, "MeshRenderer"), ComponentOps.FromText(rules, text, "Light"), ComponentOps.FromText(rules, "{nope", "MeshRenderer"));
            }),
            ("two undos", () => { doc.Undo.Undo(); doc.Undo.Undo(); }),
        };
        var states = python["states"]!.AsArray();
        Assert.Equal(states.Count, steps.Count);
        for (int i = 0; i < steps.Count; i++)
        {
            extra = null;
            var (name, act) = steps[i];
            Assert.Equal((string?)states[i]![0], name);
            act();
            Assert.Equal(PyJson.Write(states[i]![1]), PyJson.Write(doc.Data["scene"]));
            if (states[i]![2] is JsonArray expected) Assert.Equal(PyJson.Write(expected), PyJson.Write(extra));
        }
    }
}
