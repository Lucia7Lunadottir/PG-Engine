using System.Text.Json.Nodes;
using PG.Editor.Core;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Папки проекта на C# — те же сценарии, что editor/tests/test_layout_folders.py; правка нескольких (several.py).</summary>
public class ProjectLayoutTests
{
    private static string OldProject()
    {
        var folder = Directory.CreateTempSubdirectory("pg-layout").FullName;
        Directory.CreateDirectory(Path.Combine(folder, "Models", "Deep"));
        File.WriteAllText(Path.Combine(folder, "Models", "Deep", "a.txt"), "модель");
        Directory.CreateDirectory(Path.Combine(folder, "Scripts"));
        File.WriteAllText(Path.Combine(folder, "Scripts", "Mover.cs"), "struct Mover : IComponent {}");
        File.WriteAllText(Path.Combine(folder, "Input.pginput"), "{}");
        File.WriteAllText(Path.Combine(folder, "Game.csproj"), "<Compile Include=\"Scripts/**/*.cs\" /><OutputPath>.pg/bin/</OutputPath>");
        Directory.CreateDirectory(Path.Combine(folder, ".git"));
        return folder;
    }

    private static Dictionary<string, string> Tree(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Where(p => !p.Contains("/Library/") && !p.Contains("/.pg/"))
            .ToDictionary(p => Path.GetRelativePath(folder, p).Replace('\\', '/'), File.ReadAllText);

    [Fact]
    public void Migration_keeps_every_file()
    {
        var folder = OldProject();
        try
        {
            var before = Tree(folder);
            Assert.Equal(Path.Combine(folder, "Assets"), ProjectLayout.Migrate(folder));
            var after = Tree(folder);
            foreach (var (name, text) in before)
            {
                var home = name == "Game.csproj" ? name : name == "Input.pginput" ? $"ProjectSettings/{name}" : $"Assets/{name}";
                Assert.True(after.ContainsKey(home), name);
                if (name != "Game.csproj") Assert.Equal(text, after[home]);
            }
            Assert.Contains("Include=\"Assets/Scripts/**/*.cs\"", after["Game.csproj"]);
            Assert.Contains(">Library/bin/", after["Game.csproj"]);
            Assert.True(Directory.Exists(Path.Combine(folder, ".git")));
            Assert.Contains("/Library/", File.ReadAllText(Path.Combine(folder, ".gitignore")));
            Assert.False(ProjectLayout.CanMigrate(folder));
            Assert.Equal(Path.Combine(folder, "Assets"), ProjectLayout.Content(folder));
            Assert.True(ProjectLayout.IsNew(Path.Combine(folder, "Assets")));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void Failed_migration_puts_everything_back()
    {
        var folder = OldProject();
        var real = ProjectLayout.Move;
        int count = 0;
        ProjectLayout.Move = (a, b) =>
        {
            if (++count == 3) throw new IOException("диск полон");      // третий перенос из трёх: два первых должны вернуться
            real(a, b);
        };
        try
        {
            var before = Tree(folder);
            Assert.Throws<IOException>(() => ProjectLayout.Migrate(folder));
            Assert.Equal(before, Tree(folder));
            Assert.True(ProjectLayout.CanMigrate(folder));
        }
        finally
        {
            ProjectLayout.Move = real;
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void Unity_project_is_not_mistaken_for_ours_and_free_names_count_up()
    {
        var folder = Directory.CreateTempSubdirectory("pg-unity").FullName;
        try
        {
            foreach (var name in new[] { "Assets", "ProjectSettings", "Library" }) Directory.CreateDirectory(Path.Combine(folder, name));
            Assert.Equal(folder, ProjectLayout.Content(folder));
            Assert.False(ProjectLayout.CanMigrate(folder));
            Assert.Equal(Path.Combine(folder, "Assets", ".pg"), ProjectLayout.LibraryOf(Path.Combine(folder, "Assets")));
            Assert.Equal(Path.Combine(folder, "Assets 2"), ProjectLayout.FreePath(folder, "Assets"));
            Assert.Equal(Path.Combine(folder, "Папка.txt"), ProjectLayout.FreePath(folder, "Папка", ".txt"));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void Editing_several_changes_only_the_touched_axis()
    {
        var (old, fresh, own) = ((JsonArray)JsonNode.Parse("[1, 2, 3]")!, (JsonArray)JsonNode.Parse("[5, 2, 3]")!, (JsonArray)JsonNode.Parse("[9, 8, 7]")!);
        Assert.Equal("[5, 8, 7]", PyJson.Line(Several.OnlyChanged(old, fresh, own)));
        Assert.Equal("[5, 2, 7]", PyJson.Line(Several.OnlyChanged(old, fresh, own, forced: 1)));     // ось ввели в «—»: и Y у всех
        Assert.True(Several.IsVector(JsonNode.Parse("[1, 2.5]")));
        Assert.False(Several.IsVector(JsonNode.Parse("[1, true]")));
        Assert.False(Several.IsVector(JsonNode.Parse("[]")));
        Assert.Equal("3", PyJson.Line(Several.At(JsonNode.Parse("""{"a": {"b": 3}}"""), ["a", "b"])));
        Assert.Null(Several.At(JsonNode.Parse("""{"a": 1}"""), ["a", "b"]));
    }
}
