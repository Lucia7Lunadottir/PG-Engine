using System.Text.Json.Nodes;
using PG.Editor.Core;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Соседние земли на C# — как у Python (Data/neighbors.python.json, 16.12): свободные места и новая земля; высоты — побитово после распаковки.</summary>
public class NeighborLandsTests
{
    private static string Here([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetDirectoryName(here)!;

    [Fact]
    public void Neighbors_like_python()
    {
        var p = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(Here(), "Data", "neighbors.python.json")))!;
        var scene = (JsonObject)p["scene"]!;
        var points = p["points"]!.AsArray();
        for (int i = 0; i < points.Count; i++)
        {
            var found = NeighborLands.FreePlace(scene, (double)points[i]![0]!, (double)points[i]![1]!);
            var actual = found is { } f ? new JsonArray(f.Sample, new JsonArray(f.X, f.Y, f.Z)) : null;
            Assert.Equal(PyJson.Line(p["free"]![i]), PyJson.Line(actual));
        }
        foreach (var (key, expected) in p["made"]!.AsObject())
        {
            var place = expected!["place"]!.AsArray();
            var record = NeighborLands.Made(scene, key[..key.IndexOf('|')], ((double)place[0]!, (double)place[1]!, (double)place[2]!));
            var heights = PG.Core.TerrainData.Heights((string)record["components"]!["Terrain"]!["Heights"]!, 129);
            Assert.True((string?)expected["heights"] == Convert.ToBase64String(System.Runtime.InteropServices.MemoryMarshal.AsBytes(heights.AsSpan())), $"{key}: высоты не те");
            record["components"]!["Terrain"]!.AsObject().Remove("Heights");
            Assert.Equal(PyJson.Write(expected["record"]), PyJson.Write(record));
        }
    }
}
