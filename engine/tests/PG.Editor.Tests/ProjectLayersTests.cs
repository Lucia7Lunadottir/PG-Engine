using System.Text.Json.Nodes;
using PG.Editor.Core;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Слои и теги проекта на C# — как у Python (Data/layers.python.json, 16.12): чтение испорченного файла, столкновения, код, запись.</summary>
public class ProjectLayersTests
{
    private static string Here([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetDirectoryName(here)!;

    private static string W(JsonNode? node) => PyJson.Write(node);

    [Fact]
    public void Layers_load_edit_and_write_like_python()
    {
        var p = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(Here(), "Data", "layers.python.json")))!;
        var folder = Directory.CreateTempSubdirectory("pg-layers").FullName;
        try
        {
            var assets = ProjectLayout.Prepare(folder);
            File.WriteAllText(Path.Combine(folder, "ProjectSettings", ProjectLayers.File), p["raw"]!.ToJsonString());
            var data = ProjectLayers.Load(assets);
            Assert.Equal(W(p["load"]), W(data));
            Assert.Equal(W(p["all"]), W(new JsonArray([.. ProjectLayers.AllLayers(data).Select(n => (JsonNode)n)])));
            Assert.Equal(W(p["collides"]), W(new JsonArray(ProjectLayers.Collides(data, "Water", "Enemy"), ProjectLayers.Collides(data, "Enemy", "Player"))));
            Assert.Equal(W(p["set_off"]), W(ProjectLayers.SetCollides(data, "Player", "Water", false)));
            Assert.Equal(W(p["set_on"]), W(ProjectLayers.SetCollides(data, "Water", "Enemy", true)));
            Assert.Equal(W(p["remove"]), W(ProjectLayers.RemoveLayer(data, "Enemy")));
            Assert.Equal((string?)p["csharp"], ProjectLayers.CSharp(data));
            Assert.Equal(W(p["valid"]), W(new JsonArray([.. new[] { "Enemy", "enemy", "Default", "E2", "Ёж", "A_b" }.Select(n => (JsonNode)ProjectLayers.ValidName(n))])));
            ProjectLayers.Save(assets, ProjectLayers.SetCollides(data, "Player", "Water", false));
            Assert.Equal((string?)p["saved_file"], File.ReadAllText(Path.Combine(folder, "ProjectSettings", ProjectLayers.File)));
            Assert.Equal((string?)p["code_file"], File.ReadAllText(Path.Combine(folder, "Library", ProjectLayers.Code)));
            File.WriteAllText(Path.Combine(folder, "ProjectSettings", ProjectLayers.File), "{испорчен");
            Assert.Equal(W(ProjectLayers.Empty()), W(ProjectLayers.Load(assets)));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
