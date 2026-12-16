using System.Text.Json.Nodes;
using PG.Editor.Core;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Префабы на C# — те же сценарии, что editor/tests/test_prefabs.py у Python.</summary>
public class PrefabTests
{
    private static JsonObject Thing(string name, string? parent, JsonObject components, int order = 0) =>
        new() { ["name"] = name, ["parent"] = parent, ["active"] = true, ["order"] = order, ["folder"] = false, ["components"] = components };

    private static JsonObject Place(double x) => new() { ["Position"] = new JsonArray(x, 0, 0), ["Rotation"] = new JsonArray(0, 0, 0), ["Scale"] = new JsonArray(1, 1, 1) };

    /// <summary>Куб с лампой-ребёнком, превращённый в префаб: (документ, корень, лампа, путь).</summary>
    private static (Document, string, string, string) House()
    {
        var doc = new Document();
        doc.Edit("make", "scene", new Dictionary<string, JsonObject?>
        {
            ["a"] = Thing("House", null, new JsonObject { ["Transform"] = Place(0), ["MeshRenderer"] = new JsonObject { ["Color"] = "#ffffff" } }),
            ["al"] = Thing("Light", "a", new JsonObject { ["Transform"] = new JsonObject { ["Position"] = new JsonArray(0, 1, 0) }, ["Light"] = new JsonObject { ["Color"] = "#fff2cc", ["Intensity"] = 1 } }, 1),
        });
        Prefabs.Create(doc, "a", "Prefabs/House.pgprefab");
        return (doc, "a", "al", "Prefabs/House.pgprefab");
    }

    private static string Put(Document doc, string key, double x) => Prefabs.Instantiate(doc, key, (JsonObject)doc.Data["prefabs"][key]!, [x, 0, 0]);

    private static string ChildOf(Document doc, string root) => doc.Data["scene"].First(e => (string?)e.Value!["parent"] == root).Key;

    private static void Set(Document doc, string id, string component, string field, JsonNode value) => doc.Patch("x", "scene", id, ["components", component, field], value);

    private static string Get(Document doc, string id, string component, string field) => PyJson.Line(doc.Data["scene"][id]!["components"]![component]![field]);

    private static double X(Document doc, string id) => (double)Section.Number(doc.Data["scene"][id]!["components"]!["Transform"]!["Position"]![0])!;

    [Fact]
    public void Apply_changes_all_copies_but_keeps_their_own()
    {
        var (doc, a, light, key) = House();
        string b = Put(doc, key, 5), c = Put(doc, key, 10);
        Set(doc, ChildOf(doc, c), "Light", "Color", "#00ff00");          // правка только в c
        Set(doc, light, "Light", "Color", "#ff0000");
        Set(doc, light, "Light", "Intensity", 7.0);
        Assert.True(Prefabs.Find(doc, light)!.IsModified());
        Assert.False(Prefabs.Find(doc, b)!.IsModified());
        int count = doc.Undo.Count;
        Prefabs.Apply(doc, light);
        Assert.Equal("\"#ff0000\"", Get(doc, ChildOf(doc, b), "Light", "Color"));
        Assert.Equal("\"#00ff00\"", Get(doc, ChildOf(doc, c), "Light", "Color"));       // своё осталось
        Assert.Equal("7.0", Get(doc, ChildOf(doc, c), "Light", "Intensity"));           // остальное обновилось
        Assert.Equal([0.0, 5, 10], new[] { a, b, c }.Select(i => X(doc, i)));
        Assert.False(Prefabs.Find(doc, a)!.IsModified());
        Assert.Equal(count + 1, doc.Undo.Count);
        doc.Undo.Undo();
        Assert.Equal("\"#fff2cc\"", Get(doc, ChildOf(doc, b), "Light", "Color"));
    }

    [Fact]
    public void Apply_added_and_removed_objects()
    {
        var (doc, a, light, key) = House();
        var b = Put(doc, key, 5);
        doc.Edit("x", "scene", new Dictionary<string, JsonObject?> { ["tree"] = Thing("Tree", a, new JsonObject { ["Transform"] = Place(1) }, 9) });
        doc.Delete("x", "scene", [light]);
        Prefabs.Apply(doc, a);
        Assert.Equal(["Tree"], doc.Data["scene"].Where(e => (string?)e.Value!["parent"] == b).Select(e => (string?)e.Value!["name"]));
        Assert.False(Prefabs.Find(doc, b)!.IsModified());
        Assert.False(Prefabs.Find(doc, a)!.IsModified());
    }

    [Fact]
    public void Revert_and_unpack()
    {
        var (doc, a, light, key) = House();
        var b = Put(doc, key, 5);
        Set(doc, b, "MeshRenderer", "Color", "#123456");
        Set(doc, b, "Transform", "Scale", new JsonArray(3, 3, 3));
        Set(doc, ChildOf(doc, b), "Transform", "Position", new JsonArray(9, 9, 9));
        Prefabs.Revert(doc, b);
        Assert.False(Prefabs.Find(doc, b)!.IsModified());
        Assert.Equal(5, X(doc, b));
        Assert.Equal("[0, 1, 0]", Get(doc, ChildOf(doc, b), "Transform", "Position"));
        doc.Delete("x", "scene", [ChildOf(doc, b)]);
        Prefabs.Revert(doc, b);
        Assert.Equal("1", Get(doc, ChildOf(doc, b), "Light", "Intensity"));
        Prefabs.Unpack(doc, b);
        Assert.Null(Prefabs.Find(doc, b));
        Assert.Null(Prefabs.Find(doc, ChildOf(doc, b)));
        Assert.Equal(a, Prefabs.Find(doc, light)!.Root);
    }

    [Fact]
    public void Duplicate_is_also_a_copy()
    {
        var (doc, a, light, _) = House();
        var copy = doc.Duplicate("x", "scene", [a])[a];
        Set(doc, light, "Light", "Intensity", 9.0);
        Prefabs.Apply(doc, a);
        Assert.Equal("9.0", Get(doc, ChildOf(doc, copy), "Light", "Intensity"));
    }

    [Fact]
    public void Folder_and_nested_prefabs_are_refused()
    {
        var (doc, a, light, _) = House();
        Assert.Equal("prefab.nested", Assert.Throws<PrefabException>(() => Prefabs.Create(doc, light, "x")).Message);
        doc.Edit("x", "scene", new Dictionary<string, JsonObject?> { ["f"] = new JsonObject { ["name"] = "F", ["parent"] = null, ["folder"] = true, ["components"] = new JsonObject() } });
        Assert.Equal("prefab.folder", Assert.Throws<PrefabException>(() => Prefabs.Create(doc, "f", "y")).Message);
        Assert.Single(doc.Data["prefabs"]);
    }
}
