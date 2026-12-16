using System.Text.Json.Nodes;
using PG.Editor.Core;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Цвет по температуре и кривые «за жизнь» на C# — как у Python (Data/ramps.python.json, 16.12).</summary>
public class RampsTests
{
    private static string Here([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetDirectoryName(here)!;

    private static JsonArray Line(IEnumerable<JsonArray> keys) => [.. keys.Select(k => (JsonNode)k.DeepClone())];

    [Fact]
    public void Kelvin_and_ramps_like_python()
    {
        var p = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(Here(), "Data", "ramps.python.json")))!;
        var temps = p["temps"]!.AsArray().Select(t => (double)t!).ToList();
        Assert.Equal(p["hex"]!.AsArray().Select(h => (string)h!), temps.Select(Kelvin.HexColor));
        for (int i = 0; i < temps.Count; i++)
            Assert.All(p["linear"]![i]!.AsArray().Zip(Kelvin.Linear(temps[i])), x => Assert.Equal((double)x.First!, x.Second, 12));
        var curve = Ramps.Clean(p["curve_raw"]);
        Assert.Equal(PyJson.Write(p["clean"]), PyJson.Write(new JsonArray([.. curve.Select(k => (JsonNode)new JsonArray(k.Time, k.Value))])));
        Assert.Equal(PyJson.Write(p["clean_empty"]), PyJson.Write(new JsonArray([.. Ramps.Clean("nope").Select(k => (JsonNode)new JsonArray(k.Time, k.Value))])));
        var colors = Ramps.CleanColors(p["color_raw"]);
        Assert.Equal(PyJson.Write(p["clean_colors"]), PyJson.Write(new JsonArray([.. colors.Select(k => (JsonNode)new JsonArray(k.Time, k.Color, k.Opacity))])));
        Assert.Equal(PyJson.Write(p["clean_colors_empty"]), PyJson.Write(new JsonArray([.. Ramps.CleanColors(new JsonArray()).Select(k => (JsonNode)new JsonArray(k.Time, k.Color, k.Opacity))])));
        var times = p["times"]!.AsArray().Select(t => (double)t!).ToList();
        for (int i = 0; i < times.Count; i++)
        {
            Assert.Equal((double)p["at"]![i]!, Ramps.At(curve, times[i]), 9);
            var (color, opacity) = Ramps.ColorAt(colors, times[i]);
            Assert.Equal((string?)p["color_at"]![i]![0], color);
            Assert.Equal((double)p["color_at"]![i]![1]!, opacity, 12);
        }
        var keys = p["keys"]!.AsArray().Select(k => (JsonArray)k!).ToList();
        string Pair((List<JsonArray> Keys, int Chosen) r) => PyJson.Write(new JsonArray(Line(r.Keys), r.Chosen));
        Assert.Equal(PyJson.Write(p["put"]), Pair(Ramps.Put(keys, (JsonArray)JsonNode.Parse("[0.25, 5.0]")!)));
        Assert.Equal(PyJson.Write(p["move"]), PyJson.Write(new JsonArray([.. new[] { Ramps.Move(keys, 1, 2.0, 3.33333), Ramps.Move(keys, 1, -1), Ramps.Move(keys, 0, 0.7) }
            .Select(r => (JsonNode)new JsonArray(Line(r.Keys), r.Chosen))])));
        Assert.Equal(PyJson.Write(p["remove"]), PyJson.Write(new JsonArray([.. new[] { Ramps.Remove(keys, 1), Ramps.Remove(keys, 0), Ramps.Remove([(JsonArray)JsonNode.Parse("[0.0, 1.0]")!], 0) }
            .Select(r => (JsonNode)new JsonArray(Line(r.Keys), r.Chosen))])));
    }
}
