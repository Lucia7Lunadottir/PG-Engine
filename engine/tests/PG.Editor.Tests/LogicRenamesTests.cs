using System.Text.Json.Nodes;
using PG.Editor.Core;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Переименования, ошибки сборки и файлы «Логики» на C# — как у Python (Data/logic_renames.python.json, 16.12).</summary>
public class LogicRenamesTests
{
    private static string Here([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetDirectoryName(here)!;

    private static string W(JsonNode? n) => PyJson.Write(n);

    private static JsonObject Map(Dictionary<string, JsonObject> d)
    {
        var o = new JsonObject();
        foreach (var (k, v) in d) o[k] = v.DeepClone();
        return o;
    }

    [Fact]
    public void Renames_errors_and_files_like_python()
    {
        var p = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(Here(), "Data", "logic_renames.python.json")))!;
        var rules = new SchemaRules(Path.GetFullPath(Path.Combine(Here(), "../../../editor/pg_editor/data/generated")));
        var items = (JsonObject)p["items"]!;
        var before = LogicRenames.Names(items);
        Assert.Equal(W(p["before"]), W(Map(before.ToDictionary(b => b.Key, b => (JsonObject)new JsonObject()).Select(_ => _).ToDictionary(x => x.Key, x => x.Value)) is var _ ? new JsonObject(before.Select(b => KeyValuePair.Create(b.Key, (JsonNode?)new JsonArray(b.Value.Type, b.Value.File, b.Value.Name)))) : null));
        Assert.Equal(W(p["follow"]), W(Map(LogicRenames.Follow(rules, before, (JsonObject)p["after"]!))));
        Assert.Equal(W(p["rules"]!["type"]), W(Map(LogicRenames.ChangesIn(items, LogicRenames.TypeRule("Stats", "Numbers")))));
        Assert.Equal(W(p["rules"]!["value"]), W(Map(LogicRenames.ChangesIn(items, LogicRenames.ValueRule("State", "Run", "Dash")))));
        Assert.Equal(W(p["rules"]!["face"]), W(Map(LogicRenames.ChangesIn(items, LogicRenames.InterfaceRule("Use", "Usable")))));
        Assert.Equal(W(p["rules"]!["method"]), W(Map(LogicRenames.ChangesIn(items, LogicRenames.MethodRule("Use", "Interact", "Touch")))));
        var code = (string)p["code"]!;
        Assert.Equal(p["node_at"]!.AsArray().Select(x => (string?)x), Enumerable.Range(0, 19).Select(n => LogicFiles.NodeAt(code, n)));
        Assert.Equal(p["source"]!.AsArray().Select(x => (string?)x), new[] { LogicFiles.SourceOf(code), LogicFiles.SourceOf("x"), LogicFiles.SourceOf("") });
        var parsed = LogicFiles.Parse("Scripts/Logic/Door.cs:12  нет имени (CS0103)")!.Value;
        Assert.Equal(W(p["parse"]), W(new JsonArray(new JsonArray(parsed.File, parsed.Line, parsed.Text), new JsonArray())));
        Assert.Null(LogicFiles.Parse("nonsense"));
        int n = 0;
        var made = Document.MakeId;
        Document.MakeId = () => $"id{n++:D10}";
        var project = Directory.CreateTempSubdirectory("pg-logicfiles").FullName;
        try
        {
            Assert.Equal(W(p["starter"]), W(LogicFiles.Starter(rules)));
            Directory.CreateDirectory(Path.Combine(project, "Logic"));
            Directory.CreateDirectory(Path.Combine(project, "Other"));
            LogicFiles.Save(Path.Combine(project, "Logic/Door.pglogic"), (JsonObject)JsonNode.Parse("""{"x": {"type": "SendMessage", "values": {"Interface": "Use", "Method": "Interact"}}}""")!);
            LogicFiles.Save(Path.Combine(project, "Other/Door.pglogic"), []);
            Directory.CreateDirectory(Path.Combine(project, LogicFiles.Folder));
            File.WriteAllText(Path.Combine(project, LogicFiles.Folder, "Gone.cs"), "// Собрано из графа «Логика» Logic/Gone.pglogic\n");
            Assert.Equal(p["namesakes"]!.AsArray().Select(x => (string)x!), LogicFiles.Namesakes(project, "Logic/Door.pglogic"));
            Assert.Equal(W(p["orphans"]), W(new JsonArray([.. LogicFiles.Orphans(project).Select(o => (JsonNode)new JsonArray(Path.GetRelativePath(project, o.Code), o.Key))])));
            Assert.Equal((int)p["rewritten"]!, LogicRenames.RewriteFiles(project, new HashSet<string> { "Other/Door.pglogic" }, LogicRenames.MethodRule("Use", "Interact", "Touch"), rules));
            Assert.Equal((string?)p["rewritten_file"], File.ReadAllText(Path.Combine(project, "Logic/Door.pglogic")));
        }
        finally
        {
            Document.MakeId = made;
            Directory.Delete(project, true);
        }
    }
}
