using System.Text.Json.Nodes;
using PG.Editor.Core;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Микшер на C# — как у Python (Data/audio_mixer.python.json, 16.12): испорченный файл, круги групп, правки, запись.</summary>
public class AudioMixerTests
{
    private static string Here([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetDirectoryName(here)!;

    [Fact]
    public void Mixer_like_python()
    {
        var p = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(Here(), "Data", "audio_mixer.python.json")))!;
        var root = Directory.CreateTempSubdirectory("pg-mixer").FullName;
        try
        {
            var project = ProjectLayout.Prepare(root);
            File.WriteAllText(Path.Combine(root, "ProjectSettings", AudioMixer.File), p["raw"]!.ToJsonString());
            var loaded = AudioMixer.Load(project);
            Assert.Equal(PyJson.Write(p["loaded"]), PyJson.Write(loaded));
            Assert.Equal(PyJson.Write(p["standard"]), PyJson.Write(AudioMixer.Standard()));
            Assert.Equal(p["names"]!.AsArray().Select(n => (string)n!), AudioMixer.Names(loaded));
            Assert.Equal(p["on"]!.AsArray().Select(n => (bool)n!), new[] { AudioMixer.IsOn(loaded["Voice"]!.Map(), "reverb"), AudioMixer.IsOn(loaded["Music"]!.Map(), "duck"), AudioMixer.IsOn(loaded["Master"]!.Map(), "echo") });
            var doc = new Document();
            doc.Reset(new Dictionary<string, JsonObject> { ["mixer"] = (JsonObject)loaded.DeepClone() });
            Assert.Equal((string?)p["added"], AudioMixer.Add(doc, "Music"));
            Assert.Equal(PyJson.Write(p["after_add"]), PyJson.Write(doc.Data["mixer"]));
            AudioMixer.Change(doc, "Voice", new JsonObject { ["volume"] = 0.25, ["solo"] = true });
            Assert.Equal(PyJson.Write(p["after_change"]), PyJson.Write(doc.Data["mixer"]));
            AudioMixer.Remove(doc, "Voice");
            AudioMixer.Remove(doc, "Master");
            Assert.Equal(PyJson.Write(p["after_remove"]), PyJson.Write(doc.Data["mixer"]));
            AudioMixer.Save(project, doc.Data["mixer"]);
            Assert.Equal((string?)p["saved"], File.ReadAllText(Path.Combine(root, "ProjectSettings", AudioMixer.File)));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
