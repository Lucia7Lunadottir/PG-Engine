using System.Numerics;
using System.Text.Json;
using PG.Core;
using Xunit;

namespace PG.Core.Tests;

public class CoreTests
{
    private static ComponentReader Reader(string json) => new(JsonDocument.Parse(json).RootElement.Clone());

    [Fact]
    public void ReadsGoodValues()
    {
        var c = Reader("""{"a":1.5,"b":true,"v":[1,2,3],"c":"#ff8000"}""");
        Assert.Equal(1.5f, c.Float("a", 0));
        Assert.True(c.Bool("b", false));
        Assert.Equal(new Vector3(1, 2, 3), c.Vector("v", default));
        Assert.Equal(1f, c.Color("c", default).X);
        Assert.Equal(128 / 255f, c.Color("c", default).Y);
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{"a":"x","b":7,"v":[1,"2",3],"c":"#zzzzzz"}""")]
    [InlineData("""{"a":null,"b":null,"v":[1,2],"c":"red"}""")]
    [InlineData("""[]""")]
    public void BadValuesBecomeFallback(string json)
    {
        var c = Reader(json);
        Assert.Equal(9f, c.Float("a", 9));
        Assert.True(c.Bool("b", true));
        Assert.False(c.Bool("b", false));
        Assert.Equal(Vector3.One, c.Vector("v", Vector3.One));
        Assert.Equal(Vector3.UnitX, c.Color("c", Vector3.UnitX));
    }

    /// <summary>Числа получены из QQuaternion.fromEulerAngles(20, 30, 40) в редакторе.</summary>
    [Fact]
    public void RotationMatchesEditor()
    {
        var t = Transform.Read(Reader("""{"Rotation":[20,30,40]}"""));
        Assert.Equal(0.2448f, t.Rotation.X, 3);
        Assert.Equal(0.1821f, t.Rotation.Y, 3);
        Assert.Equal(0.2831f, t.Rotation.Z, 3);
        Assert.Equal(0.9093f, t.Rotation.W, 3);
    }

    [Theory]
    [InlineData("")]
    [InlineData("мусор")]
    [InlineData("AAAA")]
    [InlineData("eJw=")]
    public void BrokenTerrainIsFlat(string text)
    {
        Assert.All(TerrainData.Heights(text), h => Assert.Equal(0f, h));
        Assert.Equal(513 * 513, TerrainData.Heights(text, 513).Length);
        Assert.Equal(255, TerrainData.Paint(text)[0]);
        var both = TerrainData.Join(TerrainData.Paint(""), TerrainData.Paint("", first: false));
        Assert.Equal([255, 0, 0, 0, 0, 0, 0, 0], both[..8]);                 // пустое Paint2 — слоёв 5–8 нет
        var (low, high) = TerrainData.Split(both);
        Assert.Equal(TerrainData.Paint(""), low);
        Assert.All(high, b => Assert.Equal(0, b));
    }

    [Fact]
    public void EntityDefaults()
    {
        var e = EntityRecord.Parse(JsonDocument.Parse("""{"components":{"Light":{}}}""").RootElement);
        Assert.Null(e.Parent);
        Assert.True(e.Active);
        Assert.Contains("Light", e.Components.Keys);
    }

    [Fact]
    public void PrefabCopyHasOwnIdsAndLinks()
    {
        const string text = """
            {"root":"r","items":{"r":{"name":"Root","parent":null,"components":{"Transform":{"Position":[9,9,9],"Scale":[2,2,2]},"Chaser":{"Target":"k","Other":"outside"}}},
             "k":{"name":"Kid","parent":"r","components":{"Transform":{}}}}}
            """;
        var copy = PrefabCopy.Make(JsonDocument.Parse(text).RootElement, "new", new(1, 2, 3))!;
        var scene = new SceneRecords();
        scene.Apply(JsonDocument.Parse(copy.ToJsonString()).RootElement);
        var kid = scene.All.Keys.Single(k => k != "new");
        Assert.Equal("new", scene.All[kid].Parent);
        Assert.Null(scene.All["new"].Parent);
        var chaser = new ComponentReader(scene.All["new"].Components["Chaser"]);
        Assert.Equal((kid, "outside"), (chaser.Text("Target", ""), chaser.Text("Other", "")));
        var place = new ComponentReader(scene.All["new"].Components["Transform"]);
        Assert.Equal((new Vector3(1, 2, 3), new Vector3(2)), (place.Vector("Position", default), place.Vector("Scale", default)));
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"root":"x","items":{}}""")]
    [InlineData("""{"root":"r","items":{"r":5}}""")]
    public void BrokenPrefabIsNotCopied(string text) => Assert.Null(PrefabCopy.Make(JsonDocument.Parse(text).RootElement, "n", default));

    [Fact]
    public void CopyOfRecordWithOtherComponentsListsThem()
    {
        // копия записи (with) несла старый список Pairs: клип снимал компонент, а мир его не замечал (11.12)
        var record = EntityRecord.Parse(System.Text.Json.JsonDocument.Parse("""{"components":{"Transform":{},"Tick":{},"Light":{}},"off":["Light"]}""").RootElement);
        Assert.Equal(["Transform", "Tick"], record.Pairs.Select(p => p.Key));
        Assert.True(record.Off.ContainsKey("Light"));
        var without = record with { Components = record.Components.Where(p => p.Key != "Tick").ToDictionary() };
        Assert.Equal(["Transform"], without.Pairs.Select(p => p.Key));
    }
}
