using System.Text.Json.Nodes;
using PG.Editor.Core;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>«Свернуть в метод» и узлы из кода проекта на C# — как у Python (Data/logic_collapse.python.json, 16.12).</summary>
public class LogicCollapseTests
{
    private static string Here([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetDirectoryName(here)!;

    [Fact]
    public void Collapse_and_project_nodes_like_python()
    {
        var p = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(Here(), "Data", "logic_collapse.python.json")))!;
        var rules = new SchemaRules(Path.GetFullPath(Path.Combine(Here(), "../../../editor/pg_editor/data/generated")));
        var collapse = new LogicCollapse(rules, new LogicPorts(rules, new LogicCatalog()));
        int n = 0;
        var made = Document.MakeId;
        Document.MakeId = () => $"id{n++:D10}";
        try
        {
            var (changes, reason) = collapse.Collapse((JsonObject)p["items"]!, ["t1", "t2", "l2"], "Spin it");
            Assert.Equal((string?)p["reason"], reason);
            var actual = new JsonObject();
            foreach (var (k, v) in changes) actual[k] = v?.DeepClone();
            Assert.True(PyJson.Write(p["collapse"]) == PyJson.Write(actual), $"python {PyJson.Line(p["collapse"])}\nc#     {PyJson.Line(actual)}");
            var fails = new[]
            {
                collapse.Collapse((JsonObject)p["items"]!, [], "x").Reason, collapse.Collapse((JsonObject)p["items"]!, ["up", "t1"], "x").Reason,
                collapse.Collapse((JsonObject)p["items2"]!, ["t1", "t2"], "x").Reason, collapse.Collapse((JsonObject)p["items3"]!, ["t1", "t2"], "x").Reason,
            };
            Assert.Equal(p["fails"]!.AsArray().Select(f => (string)f!), fails);
        }
        finally
        {
            Document.MakeId = made;
        }
        var raw = (JsonObject)p["raw"]!;
        LogicProjectNodes.Use(rules, raw);
        foreach (var (name, spec) in p["specs"]!.AsObject()) Assert.Equal(PyJson.Write(spec), PyJson.Write(rules.Node("logic", name)));
        Assert.Equal(p["problems"]!.AsArray().Select(x => (string)x!), LogicProjectNodes.ProblemsOf(raw));
        LogicProjectNodes.Stale(rules, "Gone", ["Do", "A"], ["Then"]);
        Assert.Equal(PyJson.Write(p["stale"]), PyJson.Write(rules.Node("logic", "Gone")));
        LogicProjectNodes.Use(rules, []);
        Assert.Null(rules.Node("logic", "Pay"));
        Assert.Null(rules.Node("logic", "Gone"));
    }
}
