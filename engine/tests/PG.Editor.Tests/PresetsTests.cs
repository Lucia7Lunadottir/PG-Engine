using System.Text.Json.Nodes;
using PG.Editor.Core;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Заготовки «Создать», элементы интерфейса, стартовая сцена и старый интерфейс сцен — как у Python (Data/presets.python.json, 16.12).</summary>
public class PresetsTests
{
    private static string Here([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetDirectoryName(here)!;

    [Fact]
    public void Presets_like_python()
    {
        var p = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(Here(), "Data", "presets.python.json")))!;
        var rules = new SchemaRules(Path.GetFullPath(Path.Combine(Here(), "../../../editor/pg_editor/data/generated")));
        int n = 0;
        var made = Document.MakeId;
        Document.MakeId = () => $"id{n++:D10}";
        try
        {
            var doc = new Document(rules);
            var presets = new Presets(rules);
            var ui = new UiPresets(rules);
            var steps = p["steps"]!.AsArray();
            int k = 0;
            void Check(string name, string root)
            {
                Assert.Equal((string?)steps[k]![0], name);
                Assert.True(PyJson.Write(steps[k]![1]) == PyJson.Write(doc.Data["scene"]), $"{name}: c# {PyJson.Line(doc.Data["scene"])[..400]}");
                Assert.Equal((string?)steps[k]![2], root);
                k++;
            }
            foreach (var preset in new[] { "cube", "lamp", "hero3", "road", "clear_shot", "water", "door" }) Check("create " + preset, presets.Create(doc, preset));
            Check("button makes canvas", ui.Create(doc, "ui_button"));
            Check("slider in canvas", ui.Create(doc, "ui_slider"));
            var second = ui.Create(doc, "ui_button", values: new JsonObject { ["Image"] = new JsonObject { ["Color"] = "#123456" } });
            Check("second button", second);
            doc.Select("scene", [second]);
            Check("toggle into selected button", ui.Create(doc, "ui_toggle"));
            Check("sky made", presets.FindOrCreate(doc, "sky"));
            Check("sky found", presets.FindOrCreate(doc, "sky"));
            foreach (var template in new[] { "3d", "empty" }) Assert.Equal(PyJson.Write(p["starter"]![template]), PyJson.Write(presets.Starter(doc, template)));
            var file = Path.Combine(Directory.CreateTempSubdirectory("pg-old").FullName, "old.pgscene");
            File.WriteAllText(file, p["old_scene"]!.ToJsonString());
            var old = new Document(rules);
            old.Load(file);
            Assert.Equal(PyJson.Write(p["old_loaded"]), PyJson.Write(old.Data["scene"]));
            Directory.Delete(Path.GetDirectoryName(file)!, true);
        }
        finally
        {
            Document.MakeId = made;
        }
    }
}
