using System.Text.Json.Nodes;
using PG.Editor.Core;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Правка HTML на C# — как у Python (Data/html_edit.python.json, 16.12): атрибуты, стиль, надпись, удаление, вставка, перестановка.</summary>
public class HtmlEditTests
{
    private static string Here([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetDirectoryName(here)!;

    [Fact]
    public void Html_edits_like_python()
    {
        var p = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(Here(), "Data", "html_edit.python.json")))!;
        var text = (string)p["text"]!;
        var els = p["els"]!.AsObject().ToDictionary(e => e.Key, e => e.Value!.Map());
        int[] S(string n) => [.. els[n]["source"]!.AsArray().Select(x => (int)x!)];
        string[] Strings(string key) => [.. p[key]!.AsArray().Select(x => (string)x!)];
        Assert.Equal<string[]>(Strings("attr"), [HtmlEdit.SetAttribute(text, S("h1"), "class", "a \"b\" & <c>"), HtmlEdit.SetAttribute(text, S("h1"), "id", "t"), HtmlEdit.SetAttribute(text, S("h1"), "class", null),
            HtmlEdit.SetAttribute(text, S("p"), "title", "y'z"), HtmlEdit.SetAttribute(text, S("words"), "class", "w"), HtmlEdit.SetAttribute(text, S("words"), "class", null)]);
        Assert.Equal<string[]>(Strings("style"), [HtmlEdit.Style(text, els["h1"], new Dictionary<string, string?> { ["color"] = "", ["padding"] = "2px", ["margin"] = "8px" }),
            HtmlEdit.Style(text, els["h1"], new Dictionary<string, string?> { ["color"] = "", ["margin"] = "" }), HtmlEdit.Style(text, els["p"], new Dictionary<string, string?> { ["left"] = "3px" })]);
        Assert.Equal<string[]>(Strings("words"), [HtmlEdit.Words(text, els["p"], "a & <b>\nстрока")]);
        Assert.Equal(Strings("remove"), new[] { "h1", "img", "p", "root" }.Select(n => HtmlEdit.Remove(text, els[n])));
        var inserts = new[] { "h1", "img", "root", "p" }.SelectMany(n => new[] { "above", "below", "into" }.Select(w => HtmlEdit.Insert(text, els[n], w, "<i>новое</i>")));
        Assert.Equal(PyJson.Write(p["insert"]), PyJson.Write(new JsonArray([.. inserts.Select(r => (JsonNode)new JsonArray(r.Text, r.At))])));
        var moves = new[] { ("h1", "p", "below"), ("p", "h1", "above"), ("h1", "h1", "into"), ("root", "h1", "into"), ("img", "root", "into") }
            .Select(m => HtmlEdit.Move(text, els[m.Item1], els[m.Item2], m.Item3) ?? ("", -1));
        Assert.Equal(PyJson.Write(p["move"]), PyJson.Write(new JsonArray([.. moves.Select(r => (JsonNode)new JsonArray(r.Text, r.At))])));
    }
}
