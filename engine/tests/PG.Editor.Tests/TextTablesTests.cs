using System.Text.Json.Nodes;
using PG.Editor.Core;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Переводы игры в редакторе на C# — как у Python (Data/texts.python.json, 16.12): чтение, запись, вопросы, правки.</summary>
public class TextTablesTests
{
    private static string Here([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetDirectoryName(here)!;

    private static string W(JsonNode? node) => PyJson.Write(node);

    [Fact]
    public void Tables_read_write_and_edit_like_python()
    {
        var p = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(Here(), "Data", "texts.python.json")))!;
        var a = TextTables.Parse((string)p["csv"]!)!;
        var b = TextTables.Parse((string)p["tsv"]!)!;
        Assert.Equal(W(p["a"]), W(a));
        Assert.Equal(W(p["b"]), W(b));
        Assert.Equal((string?)p["write_a"], TextTables.Write(a));
        Assert.Equal((string?)p["write_b"], TextTables.Write(b));
        Assert.Null(TextTables.Parse("name,ru\nx,y\n"));
        var tables = new Dictionary<string, JsonObject> { ["a.csv"] = a, ["b.tsv"] = b };
        Assert.Equal(W(p["languages"]), W(new JsonArray([.. TextTables.Languages(tables.Values).Select(l => (JsonNode)l)])));
        JsonObject Map(Dictionary<string, string> d) { var o = new JsonObject(); foreach (var (k, v) in d) o[k] = v; return o; }
        Assert.Equal(W(p["words_en"]), W(Map(TextTables.Words(tables.Values, "English"))));
        Assert.Equal(W(p["words_de"]), W(Map(TextTables.Words(tables.Values, "German"))));
        Assert.Equal(W(p["repeated"]), W(new JsonArray([.. TextTables.Repeated([a, a]).Order(StringComparer.Ordinal).Select(k => (JsonNode)k)])));
        var found = TextTables.Find(tables, "short")!.Value;
        Assert.Equal(W(p["find"]), W(new JsonArray(found.File, found.Row)));
        Assert.Equal(W(p["cell"]), W(TextTables.WithCell(a, 1, 2, "Go")));
        var (keyed, name) = TextTables.WithKey(a, "hello", ["hello_2"]);
        Assert.Equal(W(p["key"]), W(new JsonArray(keyed, name)));
        Assert.Equal(W(p["without"]), W(TextTables.Without(a, [0, 2])));
        Assert.Equal(W(p["lang"]), W(TextTables.WithLanguage(a, "German")));
        Assert.Equal(W(p["no_lang"]), W(TextTables.WithoutLanguage(a, "Russian")));
    }
}
