using System.Numerics;
using System.Text.Json;
using Friflo.Engine.ECS;
using PG.Core;
using Xunit;

namespace PG.Simulation.Tests;

/// <summary>Двери, верёвки, пружины. Главное — не дрожат и не вылетают.</summary>
public sealed class JointTests
{
    private static World Load(string entities, out PhysicsWorld physics)
    {
        var scene = new SceneRecords();
        scene.Apply(JsonDocument.Parse("{" + entities + "}").RootElement);
        var code = new GameCode();
        Characters.AddTo(code);
        var world = new World(code);
        world.Input.Load(JsonDocument.Parse("""[{"name":"Move","bindings":[{"kind":"keys","up":"Key/W","down":"Key/S","left":"Key/A","right":"Key/D"}]},{"name":"Sprint","bindings":[{"kind":"control","path":"Key/Shift"}]}]""").RootElement);
        world.Load(scene);
        world.Physics = physics = new PhysicsWorld();
        ModelBox? Box(string id) => id == "hero" ? new ModelBox(Vector3.Zero, new(.5f, 1, .5f)) : null;
        var setups = new Dictionary<string, BodySetup>();
        foreach (var id in scene.All.Keys)
        {
            if (world.Find(id) is not { } e) continue;
            if (BodyReader.CharacterShape(scene, id, Box) is { } shape) e.AddComponent(shape);
            if (BodyReader.Read(scene, id, Box) is { } setup) physics.Add(e, setups[id] = setup);
        }
        foreach (var (id, setup) in setups)
            if (JointReader.Read(scene.All[id], setup) is { } joint) physics.Connect(world.Find(id)!.Value, joint, joint.Connected.Length > 0 ? world.Find(joint.Connected)!.Value : default);
        return world;
    }

    private static Transform At(World world, string id) => world.Find(id)!.Value.GetComponent<Transform>();

    private static void Run(World world, float seconds, Action? each = null, params string[] keys)
    {
        world.Input.Now.Clear("");
        foreach (var key in keys) world.Input.Now.Set($"Key/{key}", 1f);
        for (float t = 0; t < seconds; t += 1f / 60)
        {
            world.Step(1f / 60);
            each?.Invoke();
        }
    }

    // рама нарочно задевает дверь, а дверь стоит прямо на полу
    private const string House = """
        "floor":{"components":{"Transform":{"Position":[0,-0.5,0],"Scale":[60,1,60]},"Collider":{}}},
        "left":{"components":{"Transform":{"Position":[-0.6,1,0],"Scale":[0.3,2,0.3]},"Collider":{}}},
        "right":{"components":{"Transform":{"Position":[0.6,1,0],"Scale":[0.3,2,0.3]},"Collider":{}}},
        "top":{"components":{"Transform":{"Position":[0,2.05,0],"Scale":[1.5,0.2,0.3]},"Collider":{}}},
        "door":{"components":{"Transform":{"Position":[0,1,0],"Scale":[1,2,0.1]},"Collider":{},"Door":{}}}
        """;

    /// <summary>Дверь на месте: петля не оторвалась, не наклонилась, не улетела.</summary>
    private static void Healthy(World world, Vector3 hinge, Quaternion start)
    {
        var t = At(world, "door");
        var now = t.Position + Vector3.Transform(new Vector3(-.5f, 0, 0), t.Rotation);
        Assert.True(Vector3.Distance(now, hinge) < .06f, $"петля ушла: {now}");
        Assert.True(Vector3.Transform(Vector3.UnitY, t.Rotation).Y > .995f, "дверь наклонилась");
    }

    [Fact]
    public void QuietDoorStaysStill()
    {
        using var world = Load(House, out _);
        var start = At(world, "door");
        float moved = 0;
        Run(world, 10, () => moved = Math.Max(moved, Vector3.Distance(At(world, "door").Position, start.Position)));
        Assert.True(moved < .01f, $"{moved}");
    }

    /// <summary>patient — подождать, пока дверь закроется. Если бегать туда-сюда без остановки, героиню может и отпихнуть створкой, но дверь обязана уцелеть.</summary>
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public void HeroRunsThroughDoorManyTimes(bool parented, bool patient)
    {
        var text = House;
        var hero = "0,0.5,3";
        if (parented)       // тот же дом, но внутри повёрнутого родителя
            text = House.Replace("\"door\":{", "\"house\":{\"components\":{\"Transform\":{\"Position\":[0,0,0],\"Rotation\":[0,180,0],\"Scale\":[2,1,2]}}},\"door\":{\"parent\":\"house\",").Replace("\"Scale\":[1,2,0.1]", "\"Scale\":[0.5,2,0.05]");
        using var world = Load(text + ",\"hero\":{\"components\":{\"Transform\":{\"Position\":[" + hero + "]},\"ThirdPersonMovement\":{}}}", out _);
        var d = At(world, "door");
        float passed = 0;
        for (int i = 0; i < 12; i++)
        {
            var key = i % 2 == 0 ? "W" : "S";
            if (patient) Run(world, 3);
            world.Find("hero")!.Value.GetComponent<Transform>().Position = new Vector3(0, .5f, i % 2 == 0 ? 3 : -3);      // игрок целится в проём
            Run(world, 1.6f, () =>
            {
                var now = At(world, "door");
                Assert.True(float.IsFinite(now.Position.X + now.Rotation.W));
                if (!parented) Healthy(world, new(-.5f, 1, 0), d.Rotation);
                else Assert.True(Vector3.Transform(Vector3.UnitY, now.Rotation).Y > .995f && now.Position.Length() < 1.6f, $"{now.Position}");
            }, key, "Shift");
            if (Math.Sign(At(world, "hero").Position.Z) == (i % 2 == 0 ? -1 : 1)) passed++;
        }
        Assert.True(!patient || passed == 12, $"прошла {passed} раз из 12");
        Run(world, 1, null, "S");
        Run(world, 8);                              // доводчик
        var end = At(world, "door");
        float angle = MathF.Abs(2 * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(end.Rotation, d.Rotation)), 0, 1))) * 180 / MathF.PI;
        Assert.True(angle < 3, $"не закрылась: {angle}°");
        float shake = 0;
        Run(world, 2, () => shake = Math.Max(shake, Vector3.Distance(end.Position, At(world, "door").Position)));
        Assert.True(shake < .05f, $"дрожит: {shake}");
    }

    [Theory]
    [InlineData("true", -111, 111)]
    [InlineData("false", -1, 111)]
    public void DoorStopsAtItsLimit(string both, float low, float high)
    {
        using var world = Load(House.Replace("\"Door\":{}", "\"Door\":{\"CloseForce\":0,\"BothWays\":" + both + "}"), out _);
        foreach (var push in new[] { 40f, -40f })
        {
            for (int i = 0; i < 60; i++)
            {
                world.Find("door")!.Value.GetComponent<Velocity>().Linear = new Vector3(0, 0, push) / 4;
                world.Step(1f / 60);
                var forward = Vector3.Transform(Vector3.UnitX, At(world, "door").Rotation);
                float angle = MathF.Atan2(-forward.Z, forward.X) * 180 / MathF.PI;
                Assert.InRange(angle, low - 4, high + 4);
            }
        }
        Healthy(world, new(-.5f, 1, 0), default);
    }

    private static string Ball(string joint, string at = "0,5,0", string id = "ball") =>
        $"\"{id}\":{{\"components\":{{\"Transform\":{{\"Position\":[{at}]}},\"Collider\":{{\"Shape\":\"Sphere\"}},\"RigidBody\":{{}},\"Joint\":{joint}}}}}";

    [Fact]
    public void RopeHoldsButDoesNotPush()
    {
        using var world = Load(Ball("""{"Kind":"Rope","ConnectedAnchor":[2,0,0],"Length":3}"""), out _);
        float longest = 0;
        Run(world, 6, () => longest = Math.Max(longest, Vector3.Distance(At(world, "ball").Position, new(2, 5, 0))));
        Assert.InRange(longest, 2.9f, 3.1f);
    }

    [Fact]
    public void SpringCalmsDown()
    {
        using var world = Load(Ball("""{"Kind":"Spring","ConnectedAnchor":[0,2,0],"Spring":1.5,"Damping":0.3}"""), out _);
        float lowest = 9;
        Run(world, 2, () => lowest = Math.Min(lowest, At(world, "ball").Position.Y));
        Assert.True(lowest < 4.95f);
        Run(world, 6);
        var rest = At(world, "ball").Position;
        Run(world, 1);
        Assert.Equal(rest.Y, At(world, "ball").Position.Y, 2);
    }

    [Fact]
    public void SliderMovesOnlyAlongItsAxis()
    {
        using var world = Load(Ball("""{"Kind":"Slider","Axis":"Y","UseLimits":true,"Min":-2,"Max":1}"""), out _);
        world.Step(.1f);
        world.Find("ball")!.Value.GetComponent<Velocity>().Linear = new(5, 0, 5);
        Run(world, 4);
        var at = At(world, "ball").Position;
        Assert.InRange(at.Y, 2.9f, 3.1f);
        Assert.InRange(new Vector2(at.X, at.Z).Length(), 0, .05f);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(2, false)]
    public void FixedHoldsUntilItBreaks(float force, bool holds)
    {
        using var world = Load(Ball("{\"Kind\":\"Fixed\",\"BreakForce\":" + force + "}"), out _);
        Run(world, 2);
        Assert.Equal(holds, MathF.Abs(At(world, "ball").Position.Y - 5) < .05f);
    }

    [Fact]
    public void RemovingEitherSideIsSafe()
    {
        using var world = Load(Ball("""{"Kind":"Fixed"}""", id: "a") + "," + Ball("""{"Kind":"Rope","Connected":"a","Length":2}""", "1,5,0"), out var physics);
        Run(world, .5f);
        physics.Remove(world.Find("a")!.Value);
        Run(world, .5f);
        physics.Disconnect(world.Find("ball")!.Value);
        physics.Disconnect(world.Find("ball")!.Value);
        Run(world, 1);
        Assert.True(At(world, "ball").Position.Y < 2);
    }
}
