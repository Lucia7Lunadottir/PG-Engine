using System.Text.Json.Nodes;
using PG.Editor.Core;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Выборы для полей узлов «Логики» на C# — как у Python (Data/logic_choices.python.json, 16.12).</summary>
public class LogicChoicesTests
{
    private static string Here([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetDirectoryName(here)!;

    [Fact]
    public void Options_like_python()
    {
        var p = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(Here(), "Data", "logic_choices.python.json")))!;
        var rules = new SchemaRules(Path.GetFullPath(Path.Combine(Here(), "../../../editor/pg_editor/data/generated")));
        rules.UseProject((JsonObject)p["raw"]!);
        var project = Directory.CreateTempSubdirectory("pg-choices").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(project, "Logic"));
            Directory.CreateDirectory(Path.Combine(project, "Scenes/Sub"));
            foreach (var n in new[] { "Scenes/Main.pgscene", "Scenes/Sub/Cave.pgscene", "Menu.pgscene" }) File.WriteAllText(Path.Combine(project, n), "{}");
            File.WriteAllText(Path.Combine(project, "Logic/State.pgtype"), """{"kind": "enum", "values": ["Idle", "Run"]}""");
            File.WriteAllText(Path.Combine(project, "Logic/Stats.pgtype"), """{"kind": "struct", "fields": [{"Name": "Hp", "Type": "float"}]}""");
            File.WriteAllText(Path.Combine(project, "Logic/Use.pginterface"), """{"methods": [{"Name": "Interact", "Takes": "none"}, {"Name": "Hit", "Takes": "float"}]}""");
            var catalog = new LogicCatalog();
            catalog.TypesIn(project);
            catalog.InterfacesIn(project);
            catalog.UseScripts((JsonObject)JsonNode.Parse("""{"Mover": {"Go": [[], "none"], "Jump": [[["h", "float"]], "none"]}}""")!);
            var choices = new LogicChoices(rules, catalog);
            Document Doc(JsonNode logic, string input)
            {
                var doc = new Document();
                doc.Reset(new Dictionary<string, JsonObject> { ["logic"] = (JsonObject)logic.DeepClone(), ["input"] = (JsonObject)JsonNode.Parse(input)! });
                return doc;
            }
            var doc1 = Doc(p["logic"]!, """{"0": {"name": "Jump", "order": 1}, "1": {"name": "Move", "order": 0}, "2": {"name": "", "order": 3}}""");
            foreach (var (source, expected) in p["options"]!.AsObject())
                Assert.True(PyJson.Line(expected) == PyJson.Line(new JsonArray([.. choices.Options(source, doc1, "n", project).Select(x => (JsonNode)x)])),
                    $"{source}: python {PyJson.Line(expected)}, c# {PyJson.Line(new JsonArray([.. choices.Options(source, doc1, "n", project).Select(x => (JsonNode)x)]))}");
            var doc2 = Doc(p["logic2"]!, "{}");
            foreach (var (source, expected) in p["options2"]!.AsObject())
                Assert.Equal(PyJson.Line(expected), PyJson.Line(new JsonArray([.. choices.Options(source, doc2, "n", project).Select(x => (JsonNode)x)])));
            Assert.Equal(p["component_objects"]!.AsArray().Select(x => (string)x!), choices.ComponentObjects());
        }
        finally
        {
            Directory.Delete(project, true);
        }
    }
}
