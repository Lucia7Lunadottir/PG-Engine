using System.Text.Json;
using PG.Editor.Hierarchy;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>«Иерархия» на C#: дерево как данные — что видно, что свёрнуто, поиск, выделение с Shift, ветка «Скелет».</summary>
public sealed class HierarchyTreeTests
{
    private static HierarchyRow Row(string id, string parent = "", bool folder = false) => new(id, id, parent, true, folder, false, "");

    /// <summary>World (папка) → Hero → Sword; рядом Lamp и папка Props → Barrel.</summary>
    private static HierarchyTree Sample()
    {
        var tree = new HierarchyTree();
        tree.Show([Row("World", folder: true), Row("Hero", "World"), Row("Sword", "Hero"), Row("Lamp"), Row("Props", folder: true), Row("Barrel", "Props")]);
        return tree;
    }

    private static string[] Ids(HierarchyTree tree) => [.. tree.Shown().Select(s => s.Row.Id)];

    [Fact]
    public void RowsAreShownByParentsAndFoldersFold()
    {
        var tree = Sample();
        Assert.Equal(["World", "Hero", "Sword", "Lamp", "Props", "Barrel"], Ids(tree));
        var sword = tree.Shown().First(s => s.Row.Id == "Sword");
        Assert.Equal(2, sword.Depth);
        Assert.False(sword.HasChildren);
        tree.Toggle("World");
        Assert.Equal(["World", "Lamp", "Props", "Barrel"], Ids(tree));
        Assert.False(tree.Shown()[0].Open);
        tree.Show([Row("World", folder: true), Row("Hero", "World"), Row("Lamp")]);       // сцена поменялась — папка осталась свёрнутой
        Assert.Equal(["World", "Lamp"], Ids(tree));
        tree.Reveal("Hero");                                              // выделили в сцене — раскрылось
        Assert.Equal(["World", "Hero", "Lamp"], Ids(tree));
    }

    [Fact]
    public void SearchKeepsMatchesAndTheirParents()
    {
        var tree = Sample();
        tree.Toggle("World");
        tree.Filter = "swo";
        Assert.Equal(["World", "Hero", "Sword"], Ids(tree));              // под поиском свёрнутое раскрыто
        tree.Filter = "";
        Assert.Equal(["World", "Lamp", "Props", "Barrel"], Ids(tree));
    }

    [Fact]
    public void ShiftSelectsARangeAndAnObjectIsNotDroppedIntoItself()
    {
        var tree = Sample();
        Assert.Equal(["Hero", "Sword", "Lamp"], tree.Between("Hero", "Lamp"));
        Assert.Equal(["Hero", "Sword", "Lamp"], tree.Between("Lamp", "Hero"));
        Assert.Equal(["Lamp"], tree.Between("нет", "Lamp"));
        Assert.True(tree.Inside("Sword", "World"));
        Assert.True(tree.Inside("Hero", "Hero"));
        Assert.False(tree.Inside("World", "Sword"));
    }

    [Fact]
    public void SkeletonBranchHangsUnderItsModel()
    {
        var answer = JsonDocument.Parse("""
            {"rows": [{"id": "hero", "name": "Hero", "parent": "", "working": true, "icon": "/tmp/mesh.png"},
                      {"id": "lamp", "name": "Lamp", "parent": "", "working": false, "prefab": true}],
             "bones": {"entity": "hero", "chosen": "Arm", "names": [{"name": "Root", "parent": -1}, {"name": "Arm", "parent": 0}]}}
            """).RootElement;
        var tree = new HierarchyTree();
        tree.Show(HierarchyTree.Read(answer, "Скелет"));
        Assert.Equal(["hero", "hero/skeleton", "lamp"], Ids(tree));        // ветка сначала свёрнута
        tree.Toggle("hero/skeleton");
        Assert.Equal(["hero", "hero/skeleton", "hero/bone:Root", "hero/bone:Arm", "lamp"], Ids(tree));
        var arm = tree.Find(HierarchyTree.BoneKey("hero", "Arm"))!;
        Assert.Equal("Arm", arm.Bone);
        Assert.False(arm.IsObject);
        Assert.False(tree.Find("lamp")!.Working);
        Assert.True(tree.Find("lamp")!.Prefab);
        Assert.Equal(["hero", "lamp"], tree.Between("hero", "lamp"));      // кости в выделение с Shift не попадают
        tree.Filter = "arm";
        Assert.Empty(Ids(tree));                                           // кости в поиске не участвуют
    }
}
