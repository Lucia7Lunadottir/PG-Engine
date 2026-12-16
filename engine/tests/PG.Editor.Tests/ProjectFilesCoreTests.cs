using System.Text.Json.Nodes;
using PG.Editor.Core;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Префабы, данные, скрипты и графы на диске — как у Python (Data/project_files.python.json, 16.12).</summary>
public class ProjectFilesCoreTests
{
    private static string Here([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetDirectoryName(here)!;

    private static string W(JsonNode? n) => PyJson.Write(n);

    [Fact]
    public void Project_files_read_and_write_like_python()
    {
        var p = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(Here(), "Data", "project_files.python.json")))!;
        var rules = new SchemaRules(Path.GetFullPath(Path.Combine(Here(), "../../../editor/pg_editor/data/generated")));
        rules.UseProject((JsonObject)p["project_raw"]!);
        int n = 0;
        var before = Document.MakeId;
        Document.MakeId = () => $"id{n++:D10}";
        var root = Directory.CreateTempSubdirectory("pg-files").FullName;
        try
        {
            var project = ProjectLayout.Prepare(root);
            var prefabs = new PrefabFiles(rules);
            prefabs.OpenProject(project);
            Directory.CreateDirectory(Path.Combine(project, "Prefabs"));
            File.WriteAllText(Path.Combine(project, "Prefabs/House.pgprefab"), "{}");
            Assert.Equal(W(p["parsed"]), W(prefabs.Parse((string)p["prefab_text"]!)));
            foreach (var text in new[] { """{"format": 2}""", """{"format": 1, "root": "x", "items": {}}""", "[1]" })
                Assert.ThrowsAny<FormatException>(() => prefabs.Parse(text));
            Assert.Equal(p["free"]!.AsArray().Select(f => (string)f!), new[] { prefabs.FreeKey("House", []), prefabs.FreeKey("Дом!*", []), prefabs.FreeKey("***", ["Prefabs/Prefab.pgprefab"]) });
            Assert.Equal(W(p["make"]), W(DataFiles.Make(rules, "Weapon")));
            Assert.Equal(W(p["make_unknown"]), W(DataFiles.Make(rules, "Nope")));
            var dataFile = Path.Combine(project, "w.pgdata");
            File.WriteAllText(dataFile, """{"format": 1, "type": "Weapon", "values": {"Damage": "x", "Extra": 1}}""");
            Assert.Equal(W(p["data_load"]), W(DataFiles.Load(rules, dataFile)));
            Directory.CreateDirectory(Path.Combine(project, "Scripts/AI"));
            File.WriteAllText(Path.Combine(project, "Scripts/AI/Brain.cs"), "public struct Brain : IComponent {}\npublic struct Eyes : PG.IComponent {}");
            File.WriteAllText(Path.Combine(project, "Scripts/Mover.cs"), "struct Mover : IComponent {} struct Brain : IComponent {}");
            var declared = new JsonObject();
            foreach (var (k, v) in ScriptFiles.Declared(project)) declared[k] = v;
            Assert.Equal(W(p["declared"]), W(declared));
            Assert.Equal((string?)p["scripts_json"], File.ReadAllText(Path.Combine(root, "Library", ScriptFiles.File)));
            Assert.Equal(p["last"]!.AsArray().Select(f => (string)f!), new[] { ScriptFiles.LastFile(project, "Brain"), ScriptFiles.LastFile(project, "Gone") });
            var graph = Path.Combine(project, "g.pgshader");
            File.WriteAllText(graph, """{"format": 3, "nodes": {"a": {"type": "Add", "x": 1, "y": 2}, "b": {"type": "Add", "x": 5, "y": 2}, "l": {"type": "link", "from": ["a", "Out"], "to": ["b", "A"]}}}""");
            var (format, nodes) = GraphFiles.Read(graph, "shader", rules);
            Assert.Equal(W(p["graph_format"]), W(format));
            Assert.Equal(W(p["graph_nodes"]), W(nodes));
            var withFile = GraphFiles.WithFile(nodes, "g.pgshader");
            Assert.Equal(W(p["with_file"]), W(withFile));
            var byFile = new JsonObject();
            foreach (var (k, v) in GraphFiles.ByFile(withFile)) byFile[k] = v;
            Assert.Equal(W(p["by_file"]), W(byFile));
        }
        finally
        {
            Document.MakeId = before;
            Directory.Delete(root, true);
        }
    }
}
