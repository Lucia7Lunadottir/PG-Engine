using System.Numerics;
using System.Text.Json;
using PG.Core;
using Xunit;

namespace PG.Simulation.Tests;

/// <summary>Персонаж ходит по настоящей физике.</summary>
public sealed class CharacterTests
{
    private const string Floor = """ "floor":{"components":{"Transform":{"Position":[0,-0.5,0],"Scale":[200,1,200]},"Collider":{"Shape":"Box"}}} """;
    private const string Actions = """
        [{"name":"Move","bindings":[{"kind":"keys","up":"Key/W","down":"Key/S","left":"Key/A","right":"Key/D"}]},
         {"name":"Look","bindings":[{"kind":"control","path":"Mouse/Delta"}]},
         {"name":"Jump","bindings":[{"kind":"control","path":"Key/Space"}]},{"name":"Sprint","bindings":[{"kind":"control","path":"Key/Shift"}]},
         {"name":"Dash","bindings":[{"kind":"control","path":"Key/Q"}]}]
        """;

    private static World Load(string extra = "", string settings = "", string kind = "ThirdPersonMovement", string at = "0,0.5,0")
    {
        var scene = new SceneRecords();
        var hero = $"\"hero\":{{\"components\":{{\"Transform\":{{\"Position\":[{at}]}},\"{kind}\":{{{settings}}}}}}}";
        scene.Apply(JsonDocument.Parse("{" + string.Join(',', new[] { Floor, hero, extra }.Where(x => x.Length > 0)) + "}").RootElement);
        var code = new GameCode();
        Characters.AddTo(code);
        var world = new World(code);
        world.Failed += (_, e) => throw new InvalidOperationException("система упала", e);
        world.Input.Load(JsonDocument.Parse(Actions).RootElement);
        world.Load(scene);
        var physics = new PhysicsWorld();
        world.Physics = physics;
        ModelBox? Box(string id) => id == "hero" ? new ModelBox(Vector3.Zero, new(.5f, 1, .5f)) : null;
        foreach (var id in scene.All.Keys)
        {
            var e = world.Find(id)!.Value;
            if (BodyReader.CharacterShape(scene, id, Box) is { } shape) e.AddComponent(shape);
            if (BodyReader.Read(scene, id, Box) is { } setup) physics.Add(e, setup);
        }
        return world;
    }

    private static string Block(string id, string at, string scale, string more = "", string rotation = "0,0,0") =>
        $"\"{id}\":{{\"components\":{{\"Transform\":{{\"Position\":[{at}],\"Scale\":[{scale}],\"Rotation\":[{rotation}]}},\"Collider\":{{\"Shape\":\"Box\"}}{more}}}}}";

    private static void Run(World world, float seconds, string keys = "", float fps = 60)
    {
        foreach (var key in new[] { "W", "A", "S", "D", "Space", "Shift", "Q" }) world.Input.Now.Set($"Key/{key}", keys.Split(' ').Contains(key) ? 1 : 0);
        for (int i = 0; i < (int)MathF.Round(seconds * fps); i++) world.Step(1 / fps);
    }

    private static Vector3 At(World world, string id = "hero") => world.Find(id)!.Value.GetComponent<Transform>().Position;
    private static CharacterState State(World world) => world.Find("hero")!.Value.GetComponent<CharacterState>();

    [Fact]
    public void StandsStillOnFloor()
    {
        using var world = Load(at: "0,3,0");
        Run(world, 2);
        Assert.True(State(world).Grounded);
        Assert.Equal(.5f, At(world).Y, 2);
        var before = At(world);
        Run(world, 2);
        Assert.True((At(world) - before).Length() < .001f);
    }

    [Theory]
    [InlineData("W", 0, -3)]
    [InlineData("S", 0, 3)]
    [InlineData("A", -3, 0)]
    [InlineData("D", 3, 0)]
    [InlineData("W Shift", 0, -6)]
    public void WalksWithSetSpeed(string keys, float x, float z)
    {
        using var world = Load();
        Run(world, 1, keys);
        var start = At(world);
        Run(world, 1, keys);
        var way = At(world) - start;
        Assert.Equal(x, way.X, 1);
        Assert.Equal(z, way.Z, 1);
        // тело смотрит туда, куда идёт
        Assert.True(Vector3.Dot(world.Find("hero")!.Value.GetComponent<Transform>().Forward, Vector3.Normalize(way)) > .99f);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(144)]
    [InlineData(240)]
    public void FrameRateChangesNothing(float fps)
    {
        using var world = Load();
        Run(world, .5f, "", fps);
        Run(world, 2, "W", fps);
        Assert.Equal(-5.9f, At(world).Z, .15f);
        Run(world, .5f, "", fps);
        float top = 0;
        for (int i = 0; i < fps; i++)
        {
            Run(world, 1 / fps, i < 3 ? "Space" : "", fps);
            top = Math.Max(top, At(world).Y - .5f);
        }
        Assert.InRange(top, .95f, 1.35f);        // JumpHeight 1.2
        Assert.True(State(world).Grounded);
    }

    [Fact]
    public void WallStopsAndSlides()
    {
        using var world = Load(Block("wall", "0,2,-3", "20,4,1"));
        Run(world, 3, "W Shift");
        Assert.Equal(-2.25f, At(world).Z, .05f);
        Run(world, 1, "W D");
        Assert.True(At(world).X > 1.5f);         // вдоль стены идёт
        Assert.Equal(-2.25f, At(world).Z, .05f);
    }

    [Theory]
    [InlineData(.3f, true)]
    [InlineData(.6f, false)]
    public void LowStepIsClimbedHighIsNot(float height, bool climbed)
    {
        using var world = Load(Block("step", FormattableString.Invariant($"0,{height / 2},-4"), FormattableString.Invariant($"4,{height},4")));
        Run(world, 1.5f, "W");
        Assert.Equal(climbed ? .5f + height : .5f, At(world).Y, .03f);
        Run(world, 2.5f, "W");
        Assert.Equal(climbed, At(world).Z < -6);
    }

    [Theory]
    [InlineData(30, true)]
    [InlineData(65, false)]
    public void SlopeIsClimbedUnlessTooSteep(float angle, bool climbed)
    {
        using var world = Load(Block("ramp", "0,0,-8", "6,0.2,12", "", FormattableString.Invariant($"{angle},0,0")));
        float top = 0;
        for (int i = 0; i < 240; i++)
        {
            Run(world, 1f / 60, "W Shift");
            top = Math.Max(top, At(world).Y);
        }
        Assert.True(climbed ? top > 3 : top < 1.2f, $"{top}");
    }

    [Fact]
    public void CannotJumpTwiceButCanJustAfterEdge()
    {
        using var world = Load(Block("box", "0,1,0", "4,2,4"), at: "0,2.5,0");
        Run(world, .3f);
        Run(world, .1f, "Space");
        Run(world, .15f);
        float rising = State(world).Velocity.Y;
        Run(world, .05f, "Space");
        Assert.True(State(world).Velocity.Y < rising);
        Run(world, 1.5f);
        Assert.True(State(world).Grounded);
        for (int i = 0; i < 200 && State(world).Grounded; i++) Run(world, 1f / 60, "W");
        Run(world, 1f / 60, "W");
        Run(world, 1f / 60, "W Space");
        Assert.True(State(world).Velocity.Y > 5);
    }

    [Fact]
    public void FastFallDoesNotGoThroughFloor()
    {
        using var world = Load(at: "0,180,0");
        Run(world, 12, "", 30);
        Assert.Equal(.5f, At(world).Y, 2);
    }

    [Fact]
    public void DashIsFastAndHasCooldown()
    {
        using var world = Load();
        Run(world, .5f);
        Run(world, .05f, "Q");
        Run(world, .45f);
        float first = -At(world).Z;
        Assert.InRange(first, 1.8f, 3.2f);
        Run(world, .05f, "Q");
        Run(world, .3f);
        Assert.Equal(first, -At(world).Z, .1f);
    }

    [Fact]
    public void PushesCrateAndTouchesCoin()
    {
        using var world = Load(Block("crate", "0,0.5,-2", "1,1,1", ",\"RigidBody\":{\"Mass\":5}") + "," +
            """ "coin":{"components":{"Transform":{"Position":[3,0.5,0]},"Collider":{"Shape":"Sphere","IsTrigger":true}}} """);
        Run(world, 2, "W");
        Assert.True(At(world, "crate").Z < -2.5f, $"{At(world, "crate")}");
        using var other = Load(""" "coin":{"components":{"Transform":{"Position":[3,0.5,0]},"Collider":{"Shape":"Sphere","IsTrigger":true}}} """);
        bool got = false;
        for (int i = 0; i < 120; i++)
        {
            Run(other, 1f / 60, "D");
            got |= other.Find("coin")!.Value.HasComponent<Touched>();
        }
        Assert.True(got);
        Assert.True(At(other).X > 4);            // сквозь монету проходит
    }

    [Fact]
    public void MouseTurnsWalkAndCamera()
    {
        using var world = Load();
        world.Input.Now.Set("Mouse/Delta", new Vector2(90, 0));      // на 90° вправо
        Run(world, 1f / 60);
        world.Input.Now.Set("Mouse/Delta", Vector2.Zero);
        Run(world, 1, "W");
        Assert.True(At(world).X > 2 && MathF.Abs(At(world).Z) < .1f, $"{At(world)}");
        var pose = Characters.Camera(world, .1f)!.Value.Pose;
        Assert.InRange(At(world).X - pose.Position.X, 4.5f, 5f);         // камера сзади
    }

    [Fact]
    public void HeroWalksWhereVirtualCameraLooks()
    {
        using var world = Load();
        world.ViewYaw = -MathF.PI / 2;          // камера смотрит вправо
        Run(world, 1.5f, "W");
        Assert.True(At(world).X > 2 && MathF.Abs(At(world).Z) < .2f, $"{At(world)}");
    }

    [Fact]
    public void CameraDoesNotEnterWall()
    {
        using var world = Load(Block("wall", "0,2,2.5", "20,8,1"));
        Run(world, .2f);
        Assert.InRange(Characters.Camera(world, .1f)!.Value.Pose.Position.Z, 1f, 2f);
    }

    [Fact]
    public void FirstPersonLooksFromEyes()
    {
        using var world = Load(kind: "FirstPersonMovement");
        Run(world, 1, "S");
        var pose = Characters.Camera(world, .1f)!.Value.Pose;
        Assert.True((At(world) + new Vector3(0, .4f, 0) - pose.Position).Length() < .001f);
        Assert.True(At(world).Z > 2 && world.Find("hero")!.Value.GetComponent<Transform>().Forward.Z < -.99f);  // пятится, а не разворачивается
        Assert.True(Characters.HidesBody(world.Find("hero")!.Value));
    }

    [Fact]
    public void ModelFromFileWalksFaceFirst()
    {
        using var world = Load();
        world.Find("hero")!.Value.GetComponent<CharacterBody>().Front = MathF.PI;        // так у моделей из glTF
        Run(world, 1.5f, "W");
        var t = world.Find("hero")!.Value.GetComponent<Transform>();
        var face = -t.Forward;
        Assert.True(Vector3.Dot(face, Vector3.Normalize(State(world).Velocity)) > .99f);
    }

    [Fact]
    public void KinematicBodyStopsWhenCodeStops()
    {
        using var world = Load(Block("lift", "10,1,0", "1,1,1", ",\"RigidBody\":{\"Kinematic\":true}") + "," + Block("crate", "13,0.5,0", "1,1,1", ",\"RigidBody\":{}"));
        for (int i = 0; i < 30; i++)
        {
            world.Find("lift")!.Value.GetComponent<Transform>().Position.X += .03f;
            world.Step(1f / 60);
        }
        for (int i = 0; i < 180; i++) world.Step(1f / 60);
        Assert.Equal(13, At(world, "crate").X, 1);       // сам по себе лифт до ящика не доехал
    }

    [Theory]
    [InlineData("ThirdPersonMovement", PlayerView.Third)]
    [InlineData("FirstPersonMovement", PlayerView.First)]
    public void EditorShowsSameDefaults(string name, PlayerView view)
    {
        var folder = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(folder, "editor"))) folder = Path.GetDirectoryName(folder)!;
        var fields = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "editor/pg_editor/data/components.json"))).RootElement.GetProperty(name);
        var values = fields.EnumerateObject().Where(f => f.Value.GetProperty("kind").GetString() != "header").ToDictionary(f => f.Name, f => f.Value.GetProperty("default"));
        var filled = Character.Read(new ComponentReader(JsonSerializer.SerializeToElement(values)), view);
        Assert.Equal(Character.Read(new ComponentReader(JsonDocument.Parse("{}").RootElement), view), filled);
        Assert.All(values.Keys, key => Assert.NotNull(typeof(Character).GetField(key)));
    }

    [Fact]
    public void HeroHitsWallOnceAndLeavesOnce()
    {
        using var world = Load(Block("wall", "0,1,-3", "6,3,1"));
        var log = new List<string>();
        void Walk(float seconds, string key)
        {
            for (float t = 0; t < seconds; t += 1f / 60)
            {
                Run(world, 1f / 60, key);
                foreach (var kind in new[] { ContactKind.Enter, ContactKind.Exit })
                    foreach (var e in world.Physics!.Contacts(kind, false).Where(e => e.Self == world.Find("hero") && e.Other == world.Find("wall"))) log.Add($"{kind}");
            }
        }
        Walk(2, "W");
        var push = world.Physics!.Contacts(ContactKind.Stay, false).First(e => e.Self == world.Find("hero") && e.Other == world.Find("wall"));
        Assert.True(push.Normal.Z > .9f && MathF.Abs(push.Point.Z + 2.5f) < .2f, $"{push}");       // грань стены, в сторону героя
        Assert.Equal(["Enter"], log);               // прижалась и дрожит — но вошла один раз
        Assert.Contains(world.Physics!.Contacts(ContactKind.Stay, false), e => e.Self == world.Find("wall"));
        Walk(1, "S");
        Assert.Equal(["Enter", "Exit"], log);
    }
}
