using System.Text.Json.Nodes;
using PG.Editor.Core;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>
/// Слои краски земли на C# — как у Python (Data/terrain_layers.python.json, 16.12). Краска сравнивается распакованной:
/// сжатие zlib у Python и .NET даёт разные байты при тех же долях (кисть движка пишет землю так же, как здесь).
/// </summary>
public class TerrainLayersTests
{
    private static string Here([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetDirectoryName(here)!;

    private static (JsonObject Fields, string Paint) Decoded(JsonObject v)
    {
        var fields = new JsonObject();
        foreach (var (k, x) in v) if (k is not ("Paint" or "Paint2")) fields[k] = x?.DeepClone();
        var paint = PG.Core.TerrainData.Join(PG.Core.TerrainData.Paint(Records.Text(v["Paint"]) ?? "", 129), PG.Core.TerrainData.Paint(Records.Text(v["Paint2"]) ?? "", 129, first: false));
        return (fields, Convert.ToBase64String(paint));
    }

    [Fact]
    public void Layers_like_python()
    {
        var p = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(Here(), "Data", "terrain_layers.python.json")))!;
        var rules = new SchemaRules(Path.GetFullPath(Path.Combine(Here(), "../../../editor/pg_editor/data/generated")));
        var layers = new TerrainLayers(rules);
        var values = (JsonObject)p["values"]!;
        Assert.Equal(PyJson.Write(p["layers"]), PyJson.Write(layers.LayersOf(values)));
        Assert.Equal((int)p["added"]!, (int)TerrainLayers.Added(values)["LayerCount"]!);
        Assert.Equal((int)p["count"]!, TerrainLayers.Count(values));
        foreach (var (n, expected) in p["removed"]!.AsObject())
        {
            var (fields, paint) = Decoded(layers.Removed(values, int.Parse(n)));
            Assert.Equal(PyJson.Write(expected!["fields"]), PyJson.Write(fields));
            Assert.True((string?)expected["paint"] == paint, $"краска после удаления слоя {n} не та");
        }
        var (emptyFields, emptyPaint) = Decoded(layers.Removed((JsonObject)p["empty"]!, 1));
        Assert.Equal(PyJson.Write(p["empty_removed"]!["fields"]), PyJson.Write(emptyFields));
        Assert.Equal((string?)p["empty_removed"]!["paint"], emptyPaint);
    }
}
