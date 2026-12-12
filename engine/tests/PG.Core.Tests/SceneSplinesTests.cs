using System.Numerics;
using System.Text.Json;
using PG.Core;
using PG.Core.Terrains;
using Xunit;

namespace PG.Core.Tests;

/// <summary>Её 12.12: в загруженной сцене (LoadScene, собранная игра) маска сплайна не резала траву — сплайнов у земли не было.</summary>
public class SceneSplinesTests
{
    private static EntityRecord Record(string json) => EntityRecord.Parse(JsonDocument.Parse(json).RootElement);

    private static Dictionary<string, EntityRecord> Scene(bool active = true) => new()
    {
        ["land"] = Record("""{"name":"Terrain","components":{"Transform":{"Position":[10,1,0]},"Terrain":{"Size":100}}}"""),
        ["area"] = Record("""{"name":"Area","active":""" + (active ? "true" : "false")
            + ""","components":{"Transform":{"Position":[0,0,0],"Rotation":[0,90,0]},"TerrainSpline":{"Mode":"Mask","Layer":2,"Closed":true}}}"""),
        ["p1"] = Record("""{"name":"Point 1","parent":"area","order":1,"components":{"Transform":{"Position":[1,0,0]}}}"""),
        ["p2"] = Record("""{"name":"Point 2","parent":"area","order":2,"components":{"Transform":{"Position":[0,0,2]}}}"""),
    };

    [Fact]
    public void Terrain_gets_the_splines_with_points_from_its_middle()
    {
        var land = new ComponentReader(SceneSplines.Mixed(Scene())["land"].Components["Terrain"]);
        var line = land.Json("Splines")[0];
        Assert.Equal("Mask", line.GetProperty("Mode").GetString());
        Assert.Equal(2, line.GetProperty("Layer").GetInt32());
        var first = line.GetProperty("Points")[0];
        // точка (1,0,0) у сплайна, повёрнутого на 90° вокруг Y, в мире — (0,0,-1); от середины земли (10,1,0) — (-10,-1,-1)
        Assert.Equal(-10, first[0].GetSingle(), 3);
        Assert.Equal(-1, first[1].GetSingle(), 3);
        Assert.Equal(-1, first[2].GetSingle(), 3);
        Assert.Equal(100, land.Float("Size", 0));                               // остальное у земли — как было
    }

    [Fact]
    public void Switched_off_spline_and_plain_scene_change_nothing()
    {
        Assert.False(new ComponentReader(SceneSplines.Mixed(Scene(active: false))["land"].Components["Terrain"]).Json("Splines").ValueKind == JsonValueKind.Array);
        var plain = new Dictionary<string, EntityRecord> { ["land"] = Scene()["land"] };
        Assert.Same(plain, SceneSplines.Mixed(plain));
    }
}
