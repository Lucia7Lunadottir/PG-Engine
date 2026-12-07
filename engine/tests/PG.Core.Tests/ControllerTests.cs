using System.Numerics;
using System.Text.Json;
using PG.Core.Animation;
using Xunit;

namespace PG.Core.Tests;

public sealed class ControllerTests
{
    private const string Json = """
        {"parameters":[{"name":"Move","type":"Float"},{"name":"Ground","type":"Bool","default":1},{"name":"Hit","type":"Trigger"}],
         "layers":[{"name":"Base","weight":0,"default":"idle","states":{
            "idle":{"name":"Idle","motions":[{"clip":"idle"}]},
            "go":{"name":"Go","blend":"Move","motions":[{"clip":"run","threshold":1},{"clip":"walk","threshold":0.5}]},
            "hit":{"name":"Hit","motions":[{"clip":"hit"}]},
            "air":{"name":"Air","motions":[]}},
          "transitions":[
            {"from":"idle","to":"go","conditions":[{"parameter":"Move","mode":"Greater","value":0.1}],"duration":0.2},
            {"from":"go","to":"idle","conditions":[{"parameter":"Move","mode":"Less","value":0.1}],"duration":0},
            {"from":"any","to":"hit","conditions":[{"parameter":"Hit","mode":"If"}],"duration":0},
            {"from":"hit","to":"idle","exitTime":0.9,"duration":0},
            {"from":"idle","to":"air","conditions":[{"parameter":"Ground","mode":"IfNot"}],"duration":0},
            {"from":"idle","to":"hit"}, {"from":"nope","to":"idle"}, {"from":"idle","to":"nope"}]}]}
        """;

    private static ControllerPlayer Make(string json = Json) =>
        new(Controller.Read(JsonDocument.Parse(json).RootElement), name => (name == "hit" ? .5f : 1f, name != "hit"));

    private static string State(ControllerPlayer p) => p.Controller.Layers[0].States[p.StateOf(0)].Name;

    private static void Run(ControllerPlayer p, float seconds)
    {
        for (float t = 0; t < seconds; t += .01f) p.Step(.01f);
    }

    private static List<MotionSample> Samples(ControllerPlayer p)
    {
        var list = new List<MotionSample>();
        p.Samples(0, list);
        return list;
    }

    [Fact]
    public void StaysUntilConditionAndBlendsOver()
    {
        var p = Make();
        Run(p, 3);
        Assert.Equal("Idle", State(p));         // стрелка без условий и времени не срабатывает
        p.Set("Move", .5f);
        Run(p, .1f);
        Assert.Equal(1, Samples(p).Sum(s => s.Weight), 3);
        Assert.Contains(Samples(p), s => s.Clip == "idle");
        Assert.Contains(Samples(p), s => s.Clip == "walk");
        Run(p, .2f);
        Assert.Equal("Go", State(p));
    }

    [Theory]
    [InlineData(.2f, 1, 0)]
    [InlineData(.5f, 1, 0)]
    [InlineData(.75f, .5f, .5f)]
    [InlineData(7, 0, 1)]
    public void BlendTreeMixesNeighbours(float move, float walk, float run)
    {
        var p = Make();
        p.Set("Move", move);
        Run(p, 1);
        Assert.Equal(walk, Samples(p).Where(s => s.Clip == "walk").Sum(s => s.Weight), 2);
        Assert.Equal(run, Samples(p).Where(s => s.Clip == "run").Sum(s => s.Weight), 2);
    }

    [Fact]
    public void TriggerFiresOnceAndClipPlaysToTheEnd()
    {
        var p = Make();
        p.Set("Hit", 1);
        Run(p, .1f);
        Assert.Equal("Hit", State(p));
        Assert.Equal(0, p.Values[2]);
        Run(p, .25f);
        Assert.Equal("Hit", State(p));
        Run(p, .3f);
        Assert.Equal("Idle", State(p));
    }

    [Fact]
    public void EmptyStateGivesNothing()
    {
        var p = Make();
        p.Set("Ground", 0);
        Run(p, .1f);
        Assert.Equal("Air", State(p));
        Assert.Empty(Samples(p));
        Run(p, 2);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("""{"parameters":5,"layers":[{},{"states":[]},{"states":{"a":5},"transitions":[{"from":"a","to":"a","conditions":[{"parameter":"x"}]}],"mask":[1]}]}""")]
    public void BrokenFileIsHarmless(string json)
    {
        var p = Make(json);
        Run(p, .5f);
        for (int i = 0; i < p.Controller.Layers.Count; i++) p.Samples(i, []);
    }

    [Fact]
    public void ManyRandomParametersNeverBreakWeights()
    {
        var p = Make();
        var random = new Random(3);
        for (int i = 0; i < 20000; i++)
        {
            if (random.Next(10) == 0) p.Set(random.Next(3), random.NextSingle() * 2 - .5f);
            p.Step(random.NextSingle() * .1f);
            var samples = Samples(p);
            Assert.True(samples.Sum(s => s.Weight) <= 1.001f && samples.All(s => s.Part is >= 0 and <= 1));
        }
    }

    [Fact]
    public void LayerMovesOnlyItsBones()
    {
        // плечо -> рука; основной слой крутит плечо, верхний — только руку
        var rig = new Rig([new("Arm", -1, Vector3.Zero, Quaternion.Identity, Vector3.One, true), new("Hand", 0, Vector3.UnitX, Quaternion.Identity, Vector3.One, true)],
                          [new(0, Matrix4x4.Identity), new(1, Matrix4x4.Identity)], Matrix4x4.Identity);
        Quaternion[] Turn(float angle) => Enumerable.Repeat(Quaternion.CreateFromAxisAngle(Vector3.UnitY, angle), Clip.FramesIn(1)).ToArray();
        var body = new Clip("body", 1, true, [new("Arm") { Rotations = Turn(MathF.PI / 2) }]);
        var wave = new Clip("wave", 1, true, [new("Arm") { Rotations = Turn(0) }, new("Hand") { Rotations = Turn(1) }]);
        var main = new MixLayer();
        main.Clips.Add((body, .5f, 1));
        var top = new MixLayer { Mask = new HashSet<string> { "Hand" } };
        top.Clips.Add((wave, .5f, 1));
        var bones = new Matrix4x4[2];
        rig.Mix([main, top], bones);
        Assert.True(Vector3.Distance(Vector3.Transform(Vector3.UnitX, bones[0]), -Vector3.UnitZ) < 1e-4f);         // плечо — от основного
        Assert.True(Vector3.Distance(bones[1].Translation, -Vector3.UnitZ) < 1e-4f);                                // рука не оторвалась
        Assert.True(Quaternion.Dot(Quaternion.CreateFromRotationMatrix(bones[1]), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2 + 1)) > .999f);
    }
}
