using System.Text.Json.Nodes;
using PG.Editor.Core;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Поле текстом и поиск на C# — как у Python (Data/field_text_search.python.json, 16.12).</summary>
public class FieldTextSearchTests
{
    private static string Here([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetDirectoryName(here)!;

    private static JsonObject Python() => (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(Here(), "Data", "field_text_search.python.json")))!;

    [Fact]
    public void Field_values_read_and_write_like_python()
    {
        var p = Python();
        var wrong = new List<string>();
        foreach (var (kind, spec) in p["fields"]!.AsObject())
            foreach (var text in p["texts"]!.AsArray().Select(t => (string)t!))
            {
                var expected = PyJson.Line(p["reads"]![kind]![text]);
                var actual = PyJson.Line(FieldText.FromText(text, (JsonObject)spec!));
                if (expected != actual) wrong.Add($"{kind} «{text}»: python {expected}, c# {actual}");
            }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        var values = JsonNode.Parse("""["слово", [1, 2.5, 0.0], [1000000, 3], [1, true], [], {"a": [1, 2]}, 5, 2.5, null, true]""")!.AsArray();
        Assert.Equal(p["writes"]!.AsArray().Select(w => (string)w!), values.Select(FieldText.ToText));
    }

    [Fact]
    public void Search_finds_and_orders_like_python()
    {
        var p = Python();
        var doc = new Document();
        doc.Reset(new Dictionary<string, JsonObject> { ["scene"] = (JsonObject)p["scene"]!.DeepClone() });
        var project = Directory.CreateTempSubdirectory("pg-search").FullName;
        try
        {
            foreach (var file in p["files"]!.AsArray().Select(f => (string)f!))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(project, file))!);
                File.WriteAllText(Path.Combine(project, file), "");
            }
            var items = Search.SceneItems(doc).Concat(Search.AssetItems(project)).ToList();
            foreach (var query in p["queries"]!.AsArray().Select(q => (string)q!))
            {
                var expected = PyJson.Line(p["found"]![query]);
                var actual = PyJson.Line(new JsonArray([.. Search.Find(items, query).Select(i => (JsonNode)new JsonArray(i.Where, i.Key))]));
                Assert.True(expected == actual, $"«{query}»: python {expected}, c# {actual}");
            }
        }
        finally
        {
            Directory.Delete(project, true);
        }
    }
}

public class FieldTextEdgeTests
{
    /// <summary>Ровно на пределе Python отдаёт сам предел (у min и max из равных — первый): [10, 0, 10, 0, 0].</summary>
    [Fact]
    public void Value_on_the_bound_is_the_bound_itself()
    {
        var field = (JsonObject)JsonNode.Parse("""{"kind": "float", "default": 1.0, "min": 0, "max": 10}""")!;
        Assert.Equal("[10, 0, 10, 0, 0]", PyJson.Line(new JsonArray([.. new[] { "10", "0", "10.0", "0.0", "-0" }.Select(t => FieldText.FromText(t, field))])));
    }
}
