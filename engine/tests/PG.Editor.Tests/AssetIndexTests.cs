using System.Text.Json.Nodes;
using PG.Editor.Core;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Ссылки и указатель файлов на C# — как у Python (Data/relink.python.json и тот же сценарий, что test_assets у Python).</summary>
public class AssetIndexTests
{
    private static string Here([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetDirectoryName(here)!;

    [Fact]
    public void Relinked_like_python()
    {
        var p = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(Here(), "Data", "relink.python.json")))!;
        Assert.Equal(PyJson.Write(p["relinked"]), PyJson.Write(AssetIndex.Relinked(p["sample"], "Models/Pony.glb", "Chars/Pony.glb")));
    }

    [Fact]
    public void Files_moved_outside_the_editor_are_found_with_and_without_passport()
    {
        var root = Directory.CreateTempSubdirectory("pg-index").FullName;
        try
        {
            var project = ProjectLayout.Prepare(root);
            void Put(string name, string text) { Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(project, name))!); File.WriteAllText(Path.Combine(project, name), text); }
            Put("a.png", "картинка");
            Put("b.wav", "звук звук");
            Put(".hidden/h.png", "скрыто");
            Put("Scenes/Main.pgscene", """{"scene": {"x": {"components": {"Sprite": {"File": "a.png"}}}}}""");
            Assert.Empty(AssetIndex.Moves(project));                           // первый раз: паспорта заводятся
            var guidA = AssetIndex.GuidOf(Path.Combine(project, "a.png"));
            var guidB = AssetIndex.GuidOf(Path.Combine(project, "b.wav"));
            Assert.NotNull(guidA);
            Assert.Null(AssetIndex.GuidOf(Path.Combine(project, ".hidden/h.png")));
            Directory.CreateDirectory(Path.Combine(project, "Art"));
            File.Move(Path.Combine(project, "a.png"), Path.Combine(project, "Art/a.png"));            // с паспортом
            File.Move(Path.Combine(project, "a.png.meta"), Path.Combine(project, "Art/a.png.meta"));
            Directory.CreateDirectory(Path.Combine(project, "Sound"));
            File.Move(Path.Combine(project, "b.wav"), Path.Combine(project, "Sound/b.wav"));          // без паспорта
            File.Delete(Path.Combine(project, "b.wav.meta"));
            Put("c.pgmat", "{}");
            var moves = AssetIndex.Moves(project).OrderBy(m => m.Old).ToList();
            Assert.Equal([("a.png", "Art/a.png"), ("b.wav", "Sound/b.wav")], moves);
            Assert.Equal(guidA, AssetIndex.GuidOf(Path.Combine(project, "Art/a.png")));
            Assert.Equal(guidB, AssetIndex.GuidOf(Path.Combine(project, "Sound/b.wav")));               // номер прежний
            Assert.NotNull(AssetIndex.GuidOf(Path.Combine(project, "c.pgmat")));
            Assert.Equal([Path.Combine(project, "Scenes/Main.pgscene")], AssetIndex.RelinkFiles(project, "a.png", "Art/a.png"));
            Assert.Contains("\"Art/a.png\"", File.ReadAllText(Path.Combine(project, "Scenes/Main.pgscene")));
            Assert.Empty(AssetIndex.Moves(project));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
