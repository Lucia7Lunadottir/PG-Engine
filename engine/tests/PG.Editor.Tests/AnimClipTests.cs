using System.Text.Json.Nodes;
using PG.Editor.Core;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Клип анимации на C# — как у Python (Data/anim_clip.python.json, 16.12): чтение, правки ключей — байт в байт; выборка — до 1e-9.</summary>
public class AnimClipTests
{
    private static string Here([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetDirectoryName(here)!;

    private static string W(JsonNode? n) => PyJson.Write(n);

    private static bool Close(JsonNode? a, JsonNode? b) => (a, b) switch
    {
        (JsonArray x, JsonArray y) => x.Count == y.Count && x.Zip(y).All(p => Close(p.First, p.Second)),
        _ when Section.Number(a) is { } p && Section.Number(b) is { } q => Math.Abs(p - q) < 1e-9,
        _ => W(a) == W(b),
    };

    [Fact]
    public void Clip_edits_and_samples_like_python()
    {
        var p = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(Here(), "Data", "anim_clip.python.json")))!;
        var file = Path.Combine(Directory.CreateTempSubdirectory("pg-clip").FullName, "c.pganim");
        try
        {
            File.WriteAllText(file, p["raw"]!.ToJsonString());
            var steps = p["steps"]!.AsArray();
            int k = 0;
            void Check(string name, JsonObject actual)
            {
                Assert.Equal((string?)steps[k]![0], name);
                Assert.True(W(steps[k]![1]) == W(actual), $"{name}:\npython {PyJson.Line(steps[k]![1])}\nc#     {PyJson.Line(actual)}");
                k++;
            }
            var c = AnimClip.Load(file);
            Check("load", c);
            c = AnimClip.SetKey(c, "Rotation", "", 0.5, new JsonArray(0, 90, 0)); Check("new track", c);
            c = AnimClip.SetKey(c, "Rotation", "", 0.51, new JsonArray(0, 45, 0)); Check("same key time", c);
            c = AnimClip.SetKey(c, "Field", "Lamp.Enabled", 0.3, 1.0); Check("switch is a step", c);
            c = AnimClip.SetKey(c, "Position", "", 1.0001, new JsonArray(5, 5, 5)); Check("replace keeps mode", c);
            c = AnimClip.SetMode(c, "Position", "", 1.0, "linear"); Check("set mode", c);
            c = AnimClip.SetMode(c, "Position", "", 0.0, ""); Check("clear mode", c);
            c = AnimClip.MoveKey(c, "Position", "", 2.0, 1.005); Check("move onto neighbour", c);
            c = AnimClip.MoveKey(c, "Shape", "smile", 1.0, -3); Check("move below zero", c);
            c = AnimClip.RemoveKey(c, "Rotation", "", 0.51); Check("remove last key drops track", c);
            var times = p["times"]!.AsArray().Select(t => (double)t!).ToList();
            foreach (var (name, expected) in p["samples"]!.AsObject())
            {
                var (kind, target) = (name[..name.IndexOf('|')], name[(name.IndexOf('|') + 1)..]);
                for (int i = 0; i < times.Count; i++)
                {
                    var actual = AnimClip.Sample(c, kind, target, times[i]);
                    Assert.True(Close(expected![i], actual), $"{name} at {times[i]}: python {PyJson.Line(expected[i])}, c# {PyJson.Line(actual)}");
                }
            }
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(file)!, true);
        }
    }
}
