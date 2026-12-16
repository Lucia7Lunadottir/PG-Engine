using System.Text.Json.Nodes;
using PG.Editor.Core;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Ядро документа на C# (её 16.12: «работать без Python») ведёт себя как editor core/document.py.</summary>
public class DocumentTests
{
    private static JsonObject Obj(string json) => (JsonObject)JsonNode.Parse(json)!;

    private static JsonObject Thing(string name, string? parent = null, int order = 0) =>
        new() { ["name"] = name, ["parent"] = parent, ["active"] = true, ["order"] = order, ["folder"] = false, ["components"] = new JsonObject { ["Transform"] = new JsonObject() } };

    private static Document Made()
    {
        var doc = new Document();
        doc.Edit("make", "scene", new Dictionary<string, JsonObject?> { ["a"] = Thing("A"), ["b"] = Thing("B", "a", 1), ["c"] = Thing("C", "b", 2), ["d"] = Thing("D", null, 3) });
        return doc;
    }

    [Fact]
    public void Edit_undo_redo_and_unchanged_edit_is_not_in_history()
    {
        var doc = Made();
        Assert.Equal(1, doc.Undo.Count);
        doc.Patch("rename", "scene", "a", ["name"], "AA");
        Assert.Equal("AA", (string?)doc.Data["scene"]["a"]!["name"]);
        doc.Patch("same", "scene", "a", ["name"], "AA");
        Assert.Equal(2, doc.Undo.Count);
        doc.Undo.Undo();
        Assert.Equal("A", (string?)doc.Data["scene"]["a"]!["name"]);
        doc.Undo.Redo();
        Assert.Equal("AA", (string?)doc.Data["scene"]["a"]!["name"]);
    }

    [Fact]
    public void Dragging_with_one_label_is_one_undo_and_other_records_are_not_glued()
    {
        var doc = Made();
        for (int i = 0; i < 50; i++) doc.Patch("move", "scene", "a", ["components", "Transform", "Position"], new JsonArray(i, 0, 0), merge: "drag1");
        Assert.Equal(2, doc.Undo.Count);
        doc.Patch("move", "scene", "d", ["order"], 9, merge: "drag1");             // та же метка, другая запись — не склеивается
        Assert.Equal(3, doc.Undo.Count);
        doc.Undo.Undo();
        doc.Undo.Undo();
        Assert.False(doc.Data["scene"]["a"]!["components"]!["Transform"]!.AsObject().ContainsKey("Position"));
    }

    [Fact]
    public void Saved_state_is_never_glued_into()
    {
        var doc = Made();
        doc.Patch("move", "scene", "a", ["order"], 5, merge: "m");
        doc.Undo.SetClean();
        doc.Patch("move", "scene", "a", ["order"], 6, merge: "m");
        Assert.False(doc.Undo.IsClean);
        doc.Undo.Undo();
        Assert.True(doc.Undo.IsClean);
    }

    [Fact]
    public void Macro_is_one_undo()
    {
        var doc = Made();
        doc.Undo.BeginMacro("brush");
        doc.Patch("x", "scene", "a", ["name"], "1");
        doc.Patch("x", "scene", "d", ["name"], "2");
        doc.Undo.EndMacro();
        Assert.Equal(2, doc.Undo.Count);
        doc.Undo.Undo();
        Assert.Equal("A", (string?)doc.Data["scene"]["a"]!["name"]);
        Assert.Equal("D", (string?)doc.Data["scene"]["d"]!["name"]);
    }

    [Fact]
    public void Delete_takes_children_and_drops_them_from_selection()
    {
        var doc = Made();
        doc.Select("scene", ["c", "d"]);
        var said = new List<string>();
        doc.Selected += s => said.Add(s);
        doc.Delete("delete", "scene", ["a"]);
        Assert.Equal(["d"], doc.Data["scene"].Select(e => e.Key));
        Assert.Equal(["d"], doc.Selection["scene"]);
        Assert.Equal(["scene"], said);
        doc.Undo.Undo();
        Assert.Equal(4, doc.Data["scene"].Count);
    }

    [Fact]
    public void Duplicate_copies_children_with_new_parents_at_the_end_and_selects_copies()
    {
        var doc = Made();
        var map = doc.Duplicate("dup", "scene", ["a"]);
        Assert.Equal(3, map.Count);
        var scene = doc.Data["scene"];
        Assert.Equal(map["a"], (string?)scene[map["b"]]!["parent"]);
        Assert.Equal(map["b"], (string?)scene[map["c"]]!["parent"]);
        Assert.Null(scene[map["a"]]!["parent"]);
        Assert.Equal(4, Section.Number(scene[map["a"]]!["order"]));
        Assert.Equal([map["a"]], doc.Selection["scene"]);
    }

    [Fact]
    public void Hold_tells_windows_once()
    {
        var doc = Made();
        var told = new List<int>();
        doc.Changed += (_, ids) => told.Add(ids.Count);
        doc.Hold();
        doc.Patch("x", "scene", "a", ["name"], "1");
        doc.Patch("x", "scene", "d", ["name"], "2");
        Assert.Empty(told);
        doc.Release();
        Assert.Equal([2], told);
    }

    [Fact]
    public void Broken_file_is_refused_and_lost_parent_or_circle_becomes_root()
    {
        Assert.Throws<FormatException>(() => SceneFile.Read("{\"format\": 2}", KeepAsIs.Rules));
        Assert.Throws<FormatException>(() => SceneFile.Read("{\"format\": 1, \"scene\": {\"a\": 5}}", KeepAsIs.Rules));
        var data = SceneFile.Read("""
            {"format": 1, "scene": {
              "a": {"name": "A", "parent": "b", "components": {}},
              "b": {"name": "B", "parent": "a", "components": {}},
              "c": {"name": 7, "parent": "gone", "components": {"Light": {}}, "off": ["Light", "Transform", "Nope"], "tags": [1]}}}
            """, KeepAsIs.Rules);
        var scene = data["scene"];
        Assert.Contains(scene, e => e.Value!["parent"] is null && e.Key != "c");          // круг разорван
        Assert.Null(scene["c"]!["parent"]);
        Assert.Equal("7", (string?)scene["c"]!["name"]);
        Assert.Equal("[\"Light\"]", scene["c"]!["off"]!.ToJsonString());
        Assert.False(scene["c"]!.AsObject().ContainsKey("tags"));
        Assert.True(scene["c"]!["components"]!.AsObject().ContainsKey("Transform"));
    }

    [Fact]
    public void Graph_delete_takes_links_and_copy_keeps_links_between_copied_nodes()
    {
        var doc = new Document();
        doc.Edit("g", "shader", new Dictionary<string, JsonObject?>
        {
            ["n1"] = Obj("""{"type": "Add", "x": 0, "y": 0, "values": {}}"""),
            ["n2"] = Obj("""{"type": "Add", "x": 10, "y": 0, "values": {}}"""),
            ["n3"] = Obj("""{"type": "Add", "x": 20, "y": 0, "values": {}}"""),
            ["l1"] = Obj("""{"type": "link", "from": ["n1", "Out"], "to": ["n2", "A"]}"""),
            ["l2"] = Obj("""{"type": "link", "from": ["n2", "Out"], "to": ["n3", "A"]}"""),
        });
        var map = doc.Duplicate("dup", "shader", ["n1", "n2"]);
        Assert.Equal(8, doc.Data["shader"].Count);                                       // 5 + 2 узла и 1 провод между ними
        Assert.Equal(34.0, Section.Number(doc.Data["shader"][map["n2"]]!["x"]));
        doc.Delete("del", "shader", ["n2"]);
        Assert.False(doc.Data["shader"].ContainsKey("l1"));
        Assert.False(doc.Data["shader"].ContainsKey("l2"));
    }

    [Fact]
    public void Delta_from_the_python_editor_sets_removes_and_cuts_long_text()
    {
        var record = Obj("""{"name": "A", "components": {"Terrain": {"Heights": "2:aaaa,bbbb,cccc", "Size": 50}, "Old": {}}}""");
        var steps = (JsonArray)JsonNode.Parse("""[["cut", ["components", "Terrain", "Heights"], 7, 11, "BBBB"], ["del", ["components", "Old"]], ["set", ["components", "Terrain", "Size"], 60.0], ["set", ["tags"], ["x"]]]""")!;
        var after = DocService.Apply(record, steps);
        Assert.Equal("2:aaaa,BBBB,cccc", (string?)after["components"]!["Terrain"]!["Heights"]);
        Assert.False(after["components"]!.AsObject().ContainsKey("Old"));
        Assert.Equal("{\"name\": \"A\", \"components\": {\"Terrain\": {\"Heights\": \"2:aaaa,BBBB,cccc\", \"Size\": 60.0}}, \"tags\": [\"x\"]}", PyJson.Line(after));
    }

    [Theory]
    [InlineData(1.0, "1.0")]
    [InlineData(0.1, "0.1")]
    [InlineData(1e-05, "1e-05")]
    [InlineData(0.0001, "0.0001")]
    [InlineData(1e16, "1e+16")]
    [InlineData(123456789012345.6, "123456789012345.6")]
    [InlineData(-2.5, "-2.5")]
    [InlineData(1.5e-7, "1.5e-07")]
    public void Floats_are_written_like_python(double value, string python) => Assert.Equal(python, PyJson.Float(value));

    [Fact]
    public void Text_is_written_like_python()
    {
        var node = Obj("""{"a": [], "b": {}, "c": [1, 1.0, "при\"вет\n\u0001", true, null]}""");
        Assert.Equal("{\n \"a\": [],\n \"b\": {},\n \"c\": [\n  1,\n  1.0,\n  \"при\\\"вет\\n\\u0001\",\n  true,\n  null\n ]\n}", PyJson.Write(node));
    }

    /// <summary>
    /// Её сцены, сохранённые Python-редактором (папка PG_SCENES — сверка 16.12: Main и Forest из PG Test Project,
    /// Main и Menu из её игры): C# читает и пишет их байт в байт так же. Без папки — проверка на образце ниже.
    /// </summary>
    [Fact]
    public void Scenes_saved_by_python_come_out_the_same_byte_for_byte()
    {
        var folder = Environment.GetEnvironmentVariable("PG_SCENES");
        var files = folder is { Length: > 0 } && Directory.Exists(folder) ? Directory.GetFiles(folder, "*.pgscene") : [];
        var texts = files.Select(File.ReadAllText).ToList();
        if (texts.Count == 0) texts.Add(Sample);
        foreach (var text in texts) Assert.Equal(text, SceneFile.Text(SceneFile.Read(text, KeepAsIs.Rules)));
    }

    /// <summary>
    /// Исходные файлы её сцен (PG_SCENES/sources) C# чинит по описаниям движка (SchemaRules) и пишет — так же, как это
    /// сделал Python (PG_SCENES/*.pgscene с тем же именем): миграции, поля по умолчанию, порядок ключей, числа.
    /// </summary>
    [Fact]
    public void Her_original_scenes_are_repaired_like_python_does()
    {
        var folder = Environment.GetEnvironmentVariable("PG_SCENES");
        if (folder is not { Length: > 0 } || !Directory.Exists(System.IO.Path.Combine(folder, "sources"))) return;
        var rules = new SchemaRules(Generated());
        var files = Directory.GetFiles(System.IO.Path.Combine(folder, "sources"), "*.pgscene");
        Assert.NotEmpty(files);
        foreach (var source in files)
        {
            var expected = File.ReadAllText(System.IO.Path.Combine(folder, System.IO.Path.GetFileName(source)));
            var actual = SceneFile.Text(SceneFile.Read(File.ReadAllText(source), rules));
            if (expected != actual)
            {
                int at = Enumerable.Range(0, Math.Min(expected.Length, actual.Length)).FirstOrDefault(k => expected[k] != actual[k]);
                Assert.Fail($"{System.IO.Path.GetFileName(source)}: с {at}: python «{expected.Substring(Math.Max(0, at - 150), Math.Min(300, expected.Length - Math.Max(0, at - 150)))}» c# «{actual.Substring(Math.Max(0, at - 150), Math.Min(300, actual.Length - Math.Max(0, at - 150)))}»");
            }
        }
    }

    /// <summary>
    /// Нарочно старая сцена (Data/old_scene.pgscene: старые камера, герои, частицы, лес, свет, звук, испорченные поля,
    /// потерянный родитель, переименованный и неизвестный узлы, провода к пропавшему) и как её сохранил Python 16.12
    /// (old_scene.python.pgscene). C# чинит её так же байт в байт.
    /// </summary>
    [Fact]
    public void Old_scene_is_repaired_like_python_did()
    {
        string Here(string name) => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Generated())!, "../../../engine/tests/PG.Editor.Tests/Data", name);
        var rules = new SchemaRules(Generated());
        Assert.Equal(File.ReadAllText(Here("old_scene.python.pgscene")), SceneFile.Text(SceneFile.Read(File.ReadAllText(Here("old_scene.pgscene")), rules)));
        Assert.Throws<FormatException>(() => SceneFile.Read("{\"format\": 1, \"shader\": {\"a\": {\"type\": \"NoSuchNode\", \"x\": 0, \"y\": 0}}}", rules));
    }

    private static string Generated([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        System.IO.Path.GetFullPath(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(here)!, "../../../editor/pg_editor/data/generated"));

    private const string Sample = "{\n \"format\": 1,\n \"scene\": {\n  \"a\": {\n   \"name\": \"Пони\",\n   \"parent\": null,\n   \"active\": true,\n   \"order\": 0,\n   \"folder\": false,\n   \"components\": {\n    \"Transform\": {\n     \"Position\": [\n      1.5,\n      0,\n      -2.0\n     ]\n    }\n   }\n  }\n },\n \"prefabs\": {},\n \"shader\": {},\n \"vfx\": {},\n \"logic\": {}\n}";
}
