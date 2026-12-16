using System.Text.Json.Nodes;
using PG.Editor.Core;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Переименование компонента на C# — как у Python (Data/component_rename.python.json, 16.12).</summary>
public class ComponentRenameTests
{
    private static string Here([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetDirectoryName(here)!;

    private static JsonObject Python() => (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(Here(), "Data", "component_rename.python.json")))!;

    [Fact]
    public void Renamed_data_and_names_are_the_same_as_python()
    {
        var python = Python();
        Assert.Equal(PyJson.Write(python["renamed"]), PyJson.Write(ComponentRename.Renamed(python["sample"], "Mover", "Runner")));
        foreach (var (text, name) in python["names_of"]!.AsObject()) Assert.Equal((string?)name, ComponentRename.NameOf(text));
    }

    [Fact]
    public void Script_rename_moves_the_declaration_and_files_in_the_project()
    {
        var project = Directory.CreateTempSubdirectory("pg-rename").FullName;
        try
        {
            var script = Path.Combine(project, "Runner.cs");
            File.WriteAllText(script, "public struct Mover : IComponent { public Mover(int a) {} }");
            Assert.Equal(("Mover", "Runner"), ComponentRename.Names(Path.Combine(project, "Mover.cs"), script));
            Assert.Null(ComponentRename.Names(Path.Combine(project, "Other.cs"), script));          // объявляет не Other
            Assert.Equal(("MyGraph", "Logic3dgraph"), ComponentRename.Names("My Graph.pglogic", "3d graph.pglogic"));
            Assert.True(ComponentRename.RenameDeclaration(script, "Mover", "Runner"));
            Assert.Equal("public struct Runner : IComponent { public Runner(int a) {} }", File.ReadAllText(script));
            var scene = Path.Combine(project, "Scenes", "Main.pgscene");
            Directory.CreateDirectory(Path.GetDirectoryName(scene)!);
            File.WriteAllText(scene, PyJson.Write(JsonNode.Parse("""{"scene": {"a": {"components": {"Mover": {"Speed": 1}}}}}""")));
            File.WriteAllText(Path.Combine(project, "Scenes", "Untouched.pgscene"), PyJson.Write(JsonNode.Parse("""{"scene": {}}""")));
            Assert.Equal([scene], ComponentRename.RenameInFiles(project, "Mover", "Runner"));
            Assert.Contains("\"Runner\"", File.ReadAllText(scene));
        }
        finally
        {
            Directory.Delete(project, true);
        }
    }
}
