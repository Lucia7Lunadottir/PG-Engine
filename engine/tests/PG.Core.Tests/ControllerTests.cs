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

    private static float[] Plane(string kind, float x, float y)
    {
        var p = Make($$"""
            {"parameters":[{"name":"X","type":"Float"},{"name":"Y","type":"Float"}],"layers":[{"default":"s","states":{"s":{"tree":"{{kind}}","blend":"X","blendY":"Y","motions":[
              {"clip":"stay"},{"clip":"front","y":1},{"clip":"back","y":-1},{"clip":"left","x":-1},{"clip":"right","x":1}]} } } ] }
            """);
        p.Set("X", x);
        p.Set("Y", y);
        Run(p, .1f);
        return new[] { "stay", "front", "back", "left", "right" }.Select(n => Samples(p).Where(s => s.Clip == n).Sum(s => s.Weight)).ToArray();
    }

    [Theory]
    [InlineData("Cartesian")]
    [InlineData("Directional")]
    public void TreeOfTwoParameters(string kind)
    {
        Assert.Equal(1, Plane(kind, 0, 0)[0], 3);
        Assert.Equal(1, Plane(kind, 0, 1)[1], 3);
        Assert.Equal(1, Plane(kind, 1, 0)[4], 3);
        Assert.Equal(1, Plane(kind, 0, -5)[2], 3);          // дальше крайнего — крайний
        var half = Plane(kind, 0, .5f);
        Assert.Equal(.5f, half[0], 2);
        Assert.Equal(.5f, half[1], 2);
        var slant = Plane(kind, -.7f, .7f);
        Assert.Equal(slant[1], slant[3], 3);
        Assert.True(slant[1] > .3f && slant[2] < .01f && slant[4] < .01f);
        for (float x = -2; x <= 2; x += .37f)
            for (float y = -2; y <= 2; y += .37f) Assert.Equal(1, Plane(kind, x, y).Sum(), 3);
    }

    [Fact]
    public void ClipEventsAreHeardOncePerRound()
    {
        var p = Make();
        p.EventsOf = name => name == "hit" ? [new ClipEvent(0, "start"), new ClipEvent(.5f, "blow")] : [new ClipEvent(0, "round"), new ClipEvent(.5f, name)];
        var heard = new List<string>();
        void Listen(float seconds)
        {
            for (int i = 0; i < seconds * 100; i++)
            {
                p.Step(.01f);
                heard.AddRange(p.Said);
            }
        }
        Listen(2.8f);
        Assert.Equal(["round", "idle", "round", "idle", "round", "idle"], heard);
        heard.Clear();
        p.Set("Hit", 1);
        Listen(.4f);
        Assert.Equal(["start", "blow"], heard);
    }

    /// <summary>Стрелка из Any State в состояние, которое уже играет: без «можно в себя» её нет, с ним состояние начинается заново.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnyStateReentersThePlayingStateOnlyWhenAllowed(bool toSelf)
    {
        var p = Make(Json.Replace("\"from\":\"any\",\"to\":\"hit\",", $"\"from\":\"any\",\"to\":\"hit\",\"toSelf\":{(toSelf ? "true" : "false")},"));
        p.Set("Hit", 1);
        Run(p, .2f);
        Assert.Equal("Hit", State(p));
        float before = p.TimeOf(0, false);
        p.Set("Hit", 1);                                            // ударили ещё раз, пока удар играет
        Run(p, .05f);
        Assert.Equal("Hit", State(p));
        if (toSelf) Assert.True(p.TimeOf(0, false) < before);       // удар начался заново
        else Assert.True(p.TimeOf(0, false) > before);              // удар доигрывает; триггер ждёт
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

    /// <summary>Нога: бедро в (0,2,0), колено чуть вперёд, копыто в (0,0,0), на нём палец.</summary>
    private static Matrix4x4[] Leg(Action<BonePose> correct)
    {
        RigNode Node(string name, int parent, Vector3 at) => new(name, parent, at, Quaternion.Identity, Vector3.One, true);
        var rig = new Rig([Node("Hip", -1, new(0, 2, 0)), Node("Knee", 0, new(0, -1, -.1f)), Node("Foot", 1, new(0, -1, .1f)), Node("Toe", 2, new(0, 0, -.2f)), Node("Tail", 0, new(0, 0, 1))],
                          Enumerable.Range(0, 5).Select(i => new RigBone(i, Matrix4x4.Identity)).ToList(), Matrix4x4.Identity);
        var bones = new Matrix4x4[5];
        rig.Mix([new MixLayer()], bones, correct);
        return bones;
    }

    [Theory]
    [InlineData(0, .5f, 0)]
    [InlineData(.3f, .4f, -.6f)]
    [InlineData(0, 0, 0)]
    public void LegReachesThePoint(float x, float y, float z)
    {
        var bones = Leg(p => p.Reach("Foot", new Vector3(x, y, z), 1));
        Assert.True((bones[2].Translation - new Vector3(x, y, z)).Length() < .01f, bones[2].Translation.ToString());
        Assert.Equal(1.005f, (bones[1].Translation - bones[0].Translation).Length(), 2);        // кости не растянулись
        Assert.Equal(1.005f, (bones[2].Translation - bones[1].Translation).Length(), 2);
        Assert.True((bones[3].Translation - bones[2].Translation - new Vector3(0, 0, -.2f)).Length() < .001f);      // копыто не повернулось
        Assert.True(bones[1].Translation.Z < Vector3.Lerp(bones[0].Translation, bones[2].Translation, .5f).Z);      // колено гнётся в свою сторону
    }

    [Fact]
    public void FarPointOnlyStretchesTheLeg()
    {
        var foot = Leg(p => p.Reach("Foot", new Vector3(0, -9, 0), 1))[2].Translation;
        Assert.True(float.IsFinite(foot.Y) && foot.Y is < .05f and > -.05f, foot.ToString());
        Leg(p =>
        {
            p.Reach("Hip", default, 1);         // выше никого нет
            p.Reach("Nope", default, 1);
            p.Look("Nope", default, default, 1, 1);
        });
    }

    [Theory]
    [InlineData(3, 90)]
    [InlineData(.5f, 28.6f)]
    public void HeadLooksAtThePointWithinTheLimit(float limit, float degrees)
    {
        var bones = Leg(p => p.Look("Foot", bonesRight, -Vector3.UnitZ, 1, limit));
        var way = Vector3.Normalize(bones[3].Translation - bones[2].Translation);
        Assert.Equal(degrees, MathF.Acos(Math.Clamp(-way.Z, -1, 1)) * 180 / MathF.PI, 0);
        Assert.True(way.X > 0);
    }

    private static readonly Vector3 bonesRight = new(5, 0, 0);

    /// <summary>
    /// Её 10.12: «анимировать кости нельзя никак». Свой поворот кости (Turn) поверх поворота из клипа — отдельной дорожкой с тем
    /// же именем — добавляется к нему, а не усредняется в полупозу. И в смеси слоёв, и в готовых кадрах.
    /// </summary>
    [Fact]
    public void OwnTurnAddsToClipRotation()
    {
        var rig = new Rig([new("Arm", -1, Vector3.Zero, Quaternion.Identity, Vector3.One, true)], [new(0, Matrix4x4.Identity)], Matrix4x4.Identity);
        T[] All<T>(T v) => Enumerable.Repeat(v, Clip.FramesIn(1)).ToArray();
        var clip = new Clip("c", 1, true, [new("Armature/Arm") { Rotations = All(Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2)) },
                                          new("Arm") { Turns = All(Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2)) }]);
        var layer = new MixLayer();
        layer.Clips.Add((clip, .5f, 1));
        var bones = new Matrix4x4[1];
        rig.Mix([layer], bones);
        var whole = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI);
        Assert.True(MathF.Abs(Quaternion.Dot(Quaternion.CreateFromRotationMatrix(bones[0]), whole)) > .999f);      // 90° + 90°, а не 45°
        Assert.True(MathF.Abs(Quaternion.Dot(Quaternion.CreateFromRotationMatrix(rig.Bake(clip)[0]), whole)) > .999f);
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

    // --- группы -----------------------------------------------------------------------------------------
    private const string Groups = """
        {"parameters":[{"name":"Fly","type":"Bool"},{"name":"Fast","type":"Bool"},{"name":"Dash","type":"Trigger"},{"name":"Land","type":"Bool"}],
         "layers":[{"name":"Base","default":"idle","states":{
            "idle":{"name":"Idle","motions":[{"clip":"a"}]},
            "walk":{"name":"Walk","motions":[{"clip":"a"}]},
            "hover":{"name":"Hover","group":"air","behaviours":[{"type":"X","values":{}}],"motions":[{"clip":"a"}]},
            "soar":{"name":"Soar","group":"air","motions":[{"clip":"a"}]},
            "dive":{"name":"Dive","group":"fall","motions":[{"clip":"a"}]}},
          "groups":{"air":{"name":"Air","default":"hover"},"fall":{"name":"Fall","parent":"air","default":"dive"}},
          "transitions":[
            {"from":"idle","to":"air","conditions":[{"parameter":"Fly","mode":"If"}],"duration":0},
            {"from":"entry:air","to":"soar","conditions":[{"parameter":"Fast","mode":"If"}]},
            {"from":"entry:air","to":"fall","conditions":[{"parameter":"Dash","mode":"If"}]},
            {"from":"hover","to":"exit","conditions":[{"parameter":"Fly","mode":"IfNot"}],"duration":0},
            {"from":"dive","to":"exit","conditions":[{"parameter":"Fly","mode":"IfNot"}],"duration":0},
            {"from":"air","to":"walk","conditions":[{"parameter":"Land","mode":"If"}]}]}]}
        """;

    [Theory]
    [InlineData("", "Hover")]
    [InlineData("Fast", "Soar")]
    [InlineData("Dash", "Dive")]            // группа внутри группы
    public void GroupStartsFromEntry(string on, string expected)
    {
        var p = Make(Groups);
        if (on.Length > 0) p.Set(on, 1);
        p.Set("Fly", 1);
        p.Step(.01f);
        Assert.Equal(expected, State(p));
        Assert.Equal(0, p.Values[p.Controller.Find("Dash")]);       // триггер погас, хотя сработал по дороге
    }

    [Theory]
    [InlineData("", "Idle")]                // стрелок из группы нет — в начало того, что снаружи
    [InlineData("Land", "Walk")]
    public void ExitLeavesGroup(string on, string expected)
    {
        var p = Make(Groups);
        p.Set("Fly", 1);
        p.Step(.01f);
        if (on.Length > 0) p.Set(on, 1);
        p.Set("Fly", 0);
        p.Step(.01f);
        Assert.Equal(expected, State(p));
    }

    [Fact]
    public void InnerExitGoesToOuterGroup()
    {
        var p = Make(Groups);
        p.Set("Dash", 1);
        p.Set("Fly", 1);
        p.Step(.01f);
        p.Set("Fly", 0);
        p.Step(.01f);
        Assert.Equal("Hover", State(p));
    }

    [Fact]
    public void EventsCoverStatesAndGroups()
    {
        var p = Make(Groups);
        p.Remember = true;
        string Log() => string.Join(' ', p.TakeEvents().Select(e => (e.Enter ? "+" : "-") + (e.Group >= 0 ? "#" + p.Controller.Layers[0].Groups[e.Group].Name : p.Controller.Layers[0].States[e.State].Name)));
        p.Step(.01f);
        Assert.Equal("+Idle", Log());
        p.Set("Dash", 1);
        p.Set("Fly", 1);
        p.Step(.01f);
        Assert.Equal("+#Air +#Fall +Dive -Idle", Log());
        p.Set("Fly", 0);
        p.Step(.01f);
        Assert.Equal("+Hover -Dive -#Fall", Log());                 // из Air не выходили
        p.Step(.01f);
        Assert.Equal("+Idle -Hover -#Air", Log());
        Assert.Equal("X", p.Controller.Layers[0].States[2].Scripts[0].Type);
    }

    [Theory]
    [InlineData("""{"a":{"parent":"b","default":"b"},"b":{"parent":"a","default":"a"}}""")]
    [InlineData("""{"a":{"parent":"a","default":"exit"}}""")]
    [InlineData("""{"a":5,"b":null,"c":{"default":7}}""")]
    public void BrokenGroupsDoNotHang(string groups)
    {
        var p = Make("{\"layers\":[{\"default\":\"a\",\"groups\":" + groups + ",\"states\":{\"s\":{\"name\":\"S\",\"group\":\"a\"},\"z\":{\"name\":\"Z\"}},\"transitions\":[{\"from\":\"s\",\"to\":\"exit\",\"exitTime\":0.5},{\"from\":\"any\",\"to\":\"a\",\"exitTime\":0.1},{\"from\":\"z\",\"to\":\"exit\",\"exitTime\":0.5}]}]}");
        p.Remember = true;
        Run(p, 3);
        Assert.True(p.StateOf(0) >= 0);
    }
}
