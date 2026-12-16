using System.Text.Json.Nodes;
using PG.Editor.Core;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>
/// Действия со сценой на C# — шаг в шаг как у Python-редактора: Data/scene_ops.python.json записал Python (16.12) —
/// та же сцена, те же действия, состояние после каждого (перенос к родителю с поворотом и масштабом, выравнивание,
/// распределение, папка, разбор, включение, элемент интерфейса в панель, копирование и вставка, отмена).
/// </summary>
public class SceneOpsTests
{
    private static string Data(string name, [System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.Combine(Path.GetDirectoryName(here)!, "Data", name);

    private static string Generated([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "../../../editor/pg_editor/data/generated"));

    [Fact]
    public void Same_steps_give_the_same_scene_as_python()
    {
        var python = (JsonObject)JsonNode.Parse(File.ReadAllText(Data("scene_ops.python.json")))!;
        int n = 0;
        var before = Document.MakeId;
        Document.MakeId = () => $"id{n++:D10}";
        try
        {
            var doc = new Document(new SchemaRules(Generated()));
            doc.Reset(new Dictionary<string, JsonObject> { ["scene"] = (JsonObject)python["scene"]!.DeepClone() });
            var steps = new List<(string, Action)>
            {
                ("reparent child into other", () => SceneOps.Reparent(doc, ["child"], "other")),
                ("align x by b", () => { doc.Select("scene", ["a", "c", "b"]); SceneOps.Align(doc, ["a", "b", "c"], "x"); }),
                ("distribute z", () => SceneOps.Distribute(doc, ["a", "b", "c", "d"], "z")),
                ("folder F with a, b", () => SceneOps.CreateFolder(doc, "F", ["a", "b"])),
                ("ungroup F", () => SceneOps.Ungroup(doc, [doc.Selection["scene"][0]])),
                ("toggle a, c", () => SceneOps.ToggleActive(doc, ["a", "c"])),
                ("button into panel", () => SceneOps.Reparent(doc, ["button"], "panel")),
                ("d above a", () => SceneOps.Reparent(doc, ["d"], "a", "above")),
                ("copy paste c", () => SceneOps.PasteText(doc, "scene", SceneOps.ToText(doc, "scene", ["c"]))),
                ("two undos", () => { doc.Undo.Undo(); doc.Undo.Undo(); }),
            };
            var states = python["states"]!.AsArray();
            Assert.Equal(states.Count, steps.Count);
            for (int i = 0; i < steps.Count; i++)
            {
                var (name, act) = steps[i];
                Assert.Equal((string?)states[i]![0], name);
                act();
                Assert.Equal(PyJson.Write(states[i]![1]), PyJson.Write(doc.Data["scene"]));
            }
            Assert.Equal(9, doc.Undo.Count);
        }
        finally
        {
            Document.MakeId = before;
        }
    }
}
