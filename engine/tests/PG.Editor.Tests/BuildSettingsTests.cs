using System.Text.Json.Nodes;
using PG.Editor.Core;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Настройки проекта и профили сборки на C# — как у Python (Data/build_settings.python.json, 16.12).</summary>
public class BuildSettingsTests
{
    private static string Here([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetDirectoryName(here)!;

    [Fact]
    public void Settings_profiles_and_files_like_python()
    {
        var text = File.ReadAllText(Path.Combine(Here(), "Data", "build_settings.python.json"));
        var oldRoot = ((string)((JsonObject)JsonNode.Parse(text)!)["profiles"]![0]![0]!["folder"]!)[..^"/Build".Length];
        var root = Path.Combine(Directory.CreateTempSubdirectory("pg-build").FullName, "Моя Игра");
        var p = (JsonObject)JsonNode.Parse(text.Replace(oldRoot, root))!;
        var rules = new SchemaRules(Path.GetFullPath(Path.Combine(Here(), "../../../editor/pg_editor/data/generated")));
        try
        {
            Directory.CreateDirectory(root);
            var project = ProjectLayout.Prepare(root);
            foreach (var n in new[] { "Scenes/Main.pgscene", "Scenes/Level 2.pgscene", "Scenes/Level/Inner.pgscene", "B.pgscene", "Scripts/Mover.cs", "Scripts/Old.pgscene", "Editor/Tool.cs",
                         "Art/Hero.psd", "Art/Hero.png", ".hidden/x.pgscene", "Models/Tree.glb", "Models/.cache", "Sub/Scripts/Kept.pgscene", "readme.CS" })
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(project, n))!);
                File.WriteAllText(Path.Combine(project, n), "");
            }
            var settings = Path.Combine(root, "ProjectSettings");
            File.WriteAllText(Path.Combine(settings, BuildSettings.File), """
                {"name": "Old Name", "company": "Pony", "version": "2.0", "title": "  ", "target": "win-x64", "graphics": "Direct3D12", "width": "wide", "height": 720,
                 "defines": "A;B, 3x ; C_d A", "scenes": ["Scenes/Main.pgscene", "Gone.pgscene"], "vsync": 1}
                """);
            Assert.Equal(PyJson.Write(p["settings_first"]), PyJson.Write(ProjectSettings.Load(rules, project)));
            File.WriteAllText(Path.Combine(settings, ProjectSettings.File), """{"Game": {"Name": "  ", "Version": 3}, "Graphics": {"Nope": 1}}""");
            Assert.Equal(PyJson.Write(p["settings_second"]), PyJson.Write(ProjectSettings.Load(rules, project)));
            File.Delete(Path.Combine(settings, ProjectSettings.File));
            File.WriteAllText(Path.Combine(settings, BuildSettings.File), """
                {"name": "Old Name", "company": "Pony", "version": "2.0", "title": "  ", "target": "win-x64", "graphics": "Direct3D12", "width": "wide", "height": 720,
                 "defines": "A;B, 3x ; C_d A", "scenes": ["Scenes/Main.pgscene", "Gone.pgscene"], "vsync": 1}
                """);
            JsonArray Pair((List<JsonObject> Profiles, int Active) r) => new(new JsonArray([.. r.Profiles.Select(x => (JsonNode)x)]), r.Active);
            Assert.Equal(PyJson.Write(p["profiles"]), PyJson.Write(Pair(BuildSettings.LoadProfiles(project))));
            File.WriteAllText(Path.Combine(settings, BuildSettings.File), """
                {"active": "Demo", "profiles": [{"title": "Demo", "target": "linux-x64", "auto_graphics": false, "graphics": ["Direct3D11", "Vulkan", "Vulkan"]}, {"title": "Demo"}, "junk", {"target": "mac"}]}
                """);
            Assert.Equal(PyJson.Write(p["profiles_new"]), PyJson.Write(Pair(BuildSettings.LoadProfiles(project))));
            Assert.Equal(p["scenes"]!.AsArray().Select(s => (string)s!), BuildSettings.AllScenes(project));
            Assert.Equal(p["files"]!.AsArray().Select(s => (string)s!), BuildSettings.Files(project).Select(f => Path.GetRelativePath(project, f)));
            Assert.Equal(p["defines"]!.AsArray().Select(s => (string)s!), BuildSettings.Defines("A;B, 3x ; C_d A ёж"));
            Assert.Equal(p["safe"]!.AsArray().Select(s => (string)s!), new[] { "Моя игра!", "***", " a/b " }.Select(BuildSettings.SafeName));
            Assert.Equal((string?)p["free"], BuildSettings.FreeTitle("Demo", ["Demo", "Demo 2"]));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(root)!, true);
        }
    }
}
