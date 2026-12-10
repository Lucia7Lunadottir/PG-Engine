using System.Numerics;
using System.Text.Json;
using Xunit;

namespace PG.Core.Tests;

public class VfxGraphTests
{
    private static VfxGraph Read(string json) => VfxGraph.Read(JsonDocument.Parse(json).RootElement, (_, _) => new Vector4[VfxGraph.RampSteps]);

    private const string Simple = """
        {"s":{"type":"Spawn","values":{"Rate":30,"Capacity":700,"Space":"Local"}},"i":{"type":"Initialize","values":{"Lifetime":3}},"u":{"type":"Update","values":{"Gravity":5}},
         "o":{"type":"OutputBillboard","values":{"Blend":"Transparent","Stretch":0.5}},"f":{"type":"Float","values":{"Value":4,"Name":"Power"}},
         "a":{"type":"link","from":["s","Particles"],"to":["i","Particles"]},"b":{"type":"link","from":["i","Particles"],"to":["u","Particles"]},"c":{"type":"link","from":["u","Particles"],"to":["o","Particles"]}
        """;

    [Fact]
    public void ChainBecomesSystem()
    {
        var system = Assert.Single(Read(Simple + "}").Systems);
        Assert.Equal((700, true), (system.Spawn.Capacity, system.Spawn.Local));
        Assert.Equal(30, system.Rate([], 0));
        var output = Assert.Single(system.Outputs);
        Assert.Equal((false, .5f), (output.Additive, output.Stretch));
        Assert.Contains("exp(-max(", system.Body);
    }

    [Fact]
    public void NumbersDoNotChangeTheProgramAndNamedOnesCanBeSet()
    {
        var wired = Simple + ""","w":{"type":"link","from":["f","Value"],"to":["i","Size"]},"r":{"type":"link","from":["f","Value"],"to":["s","Rate"]}}""";
        var (a, b) = (Read(wired), Read(wired.Replace("\"Lifetime\":3", "\"Lifetime\":9").Replace("\"Value\":4", "\"Value\":8")));
        Assert.Equal(a.Systems[0].Id, b.Systems[0].Id);
        int i = a.Values.ToList().FindIndex(v => v.Name == "Power");
        Assert.Equal(4, a.Values[i].Value.X);
        var own = a.Values.Select(v => v.Value).ToArray();
        own[i] = new Vector4(55);
        Assert.Equal(55, a.Systems[0].Rate(own, 0));
    }

    [Fact]
    public void TwoSourcesAreTwoSystemsAndBranchIsTwoPictures()
    {
        var graph = Read(Simple + """
            ,"o2":{"type":"OutputMesh","values":{}},"d":{"type":"link","from":["u","Particles"],"to":["o2","Particles"]},
             "s2":{"type":"Burst","values":{"Count":7}},"o3":{"type":"OutputBillboard","values":{}},"e":{"type":"link","from":["s2","Particles"],"to":["o3","Particles"]},"s3":{"type":"Spawn","values":{}}}
            """);
        Assert.Equal([2, 1], graph.Systems.Select(s => s.Outputs.Count));
        Assert.Equal(7, graph.Systems[1].Spawn.Burst);
    }

    [Fact]
    public void ReroutesAndCommentsAreOnlyForTheEye()
    {
        // перегибы и рамки (её 11.12): система та же, что без них — и по проводу частиц, и по проводу числа (цепочка из двух)
        var direct = Read(Simple + ""","w":{"type":"link","from":["f","Value"],"to":["i","Size"]}}""");
        var bent = Read(Simple.Replace("""["u","Particles"],"to":["o","Particles"]""", """["u","Particles"],"to":["r1","In"]""") + """
            ,"r1":{"type":"Reroute"},"r2":{"type":"Reroute"},"r3":{"type":"Reroute"},"note":{"type":"Comment","values":{"Text":"дым"}},
             "x":{"type":"link","from":["r1","Out"],"to":["o","Particles"]},
             "y":{"type":"link","from":["f","Value"],"to":["r2","In"]},"z":{"type":"link","from":["r2","Out"],"to":["r3","In"]},"q":{"type":"link","from":["r3","Out"],"to":["i","Size"]}}
            """);
        var (a, b) = (Assert.Single(direct.Systems), Assert.Single(bent.Systems));
        Assert.Equal(a.Id, b.Id);
        Assert.Equal(a.Body, b.Body);
        Assert.Single(b.Outputs);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("""{"s":{"type":"Spawn"},"a":{"type":"link","from":["s","Particles"],"to":["x","Particles"]}}""")]
    [InlineData("""{"s":{"type":"Spawn"},"u":{"type":"Update"},"a":{"type":"link","from":["s","Particles"],"to":["u","Particles"]},"b":{"type":"link","from":["u","Particles"],"to":["u","Particles"]}}""")]
    public void BrokenGraphIsEmpty(string json) => Assert.Empty(Read(json).Systems);
}
