using System.Text.Json.Nodes;
using PG.Editor.Core;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>
/// Выборы для полей «Свойств», слоты материалов и состав моделей на C# — как у Python на её PG Test Project
/// (Data/field_choices.python.json, 16.12: сцена Main). Проекта нет на этом компьютере — сверка с ним пропускается.
/// </summary>
public class FieldChoicesTests
{
    private static string Here([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetDirectoryName(here)!;

    private static readonly string Project = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Документы", "PG Test Project", "Assets");

    private static JsonNode? Rows(List<string[]>? rows) => rows is null ? null : new JsonArray([.. rows.Select(r => (JsonNode)new JsonArray([.. r.Select(x => (JsonNode)x)]))]);

    [Fact]
    public void Her_project_choices_like_python()
    {
        var p = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(Here(), "Data", "field_choices.python.json")))!;
        Assert.Equal(PyJson.Write(p["keyed"]), PyJson.Write(MeshMaterials.Keyed((JsonObject)JsonNode.Parse("""{"Body": "a.pgmat", "#0": "b.pgmat", "Eye": "c.pgmat"}""")!,
            [("#0", "Body"), ("#1", "Body"), ("#2", "Eye")])));
        if (!Directory.Exists(Project)) return;
        var rules = new SchemaRules(Path.GetFullPath(Path.Combine(Here(), "../../../editor/pg_editor/data/generated")));
        var doc = new Document(rules);
        doc.Load(Path.Combine(Project, "Scenes/Main.pgscene"));
        var materials = new MeshMaterials(rules);
        var choices = new FieldChoices(materials);
        foreach (var (id, kinds) in p["choices"]!.AsObject())
            foreach (var (kind, expected) in kinds!.AsObject())
                Assert.True(PyJson.Line(expected) == PyJson.Line(Rows(choices.Choices(doc, Project, id, kind))), $"{id} {kind}: python {PyJson.Line(expected)[..Math.Min(300, PyJson.Line(expected).Length)]}");
        foreach (var (model, contents) in p["contents"]!.AsObject())
        {
            Assert.Equal(PyJson.Write(contents), PyJson.Write(GlbInfo.Contents(Path.Combine(Project, model))));
            Assert.Equal(PyJson.Write(p["bones"]![model]), PyJson.Write(new JsonArray([.. GlbInfo.Bones(Path.Combine(Project, model)).Select(b => (JsonNode)new JsonArray(b.Bone, b.Parent))])));
        }
        foreach (var (id, used) in p["used"]!.AsObject())
            Assert.Equal(used!.AsArray().Select(u => (string)u!), materials.Used(doc, Project, doc.Data["scene"][id]!["components"]!["MeshRenderer"]!.Map()));
    }
}
