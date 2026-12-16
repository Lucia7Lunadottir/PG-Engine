using System.Text.Json.Nodes;
using PG.Editor.Core;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>
/// Клипы проекта и оглавление .glb на C# — как у Python на её PG Test Project (Data/project_clips.python.json, 16.12:
/// 82 клипа, фигуры мимики 40 моделей). Проекта нет на этом компьютере — проверка на нём пропускается.
/// </summary>
public class ProjectClipsTests
{
    private static string Here([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetDirectoryName(here)!;

    private static readonly string Project = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Документы", "PG Test Project", "Assets");

    [Fact]
    public void Her_project_clips_and_shapes_are_the_same_as_python()
    {
        if (!Directory.Exists(Project)) return;
        var p = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(Here(), "Data", "project_clips.python.json")))!;
        var clips = ProjectClips.InProject(Project);
        Assert.Equal(p["clips"]!.AsArray().Select(c => (string)c!), clips);
        Assert.Equal(p["titles"]!.AsArray().Select(c => (string)c!), clips.Select(ProjectClips.Title));
        foreach (var (model, shapes) in p["shapes"]!.AsObject())
            Assert.Equal(shapes!.AsArray().Select(s => (string)s!), GlbInfo.Shapes(Path.Combine(Project, model)));
    }

    [Fact]
    public void Broken_glb_is_refused_and_titles_read_well()
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, "not a model at all");
            Assert.Throws<FormatException>(() => GlbInfo.Animations(file));
            Assert.Equal("Run  (Pony.glb)", ProjectClips.Title("Models/Pony.glb#Run"));
            Assert.Equal("Walk", ProjectClips.Title("Anims/Walk.pganim"));
        }
        finally
        {
            File.Delete(file);
        }
    }
}
