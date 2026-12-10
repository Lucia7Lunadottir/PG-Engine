using System.Numerics;
using System.Text.Json;
using PG.Core;
using Xunit;

namespace PG.Simulation.Tests;

/// <summary>Полёт пегаса (FlyController из World without Time, её 10.12): парит медленнее, чем падает, взлетает, пикирует.</summary>
[Collection("World")]
public sealed class FlyTests
{
    private const string Actions = """
        [{"name":"Move","bindings":[{"kind":"keys","up":"Key/W","down":"Key/S","left":"Key/A","right":"Key/D"}]},
         {"name":"Look","bindings":[{"kind":"control","path":"Mouse/Delta"}]},
         {"name":"Jump","bindings":[{"kind":"control","path":"Key/Space"}]},
         {"name":"Glide","bindings":[{"kind":"control","path":"Key/Space"}]},
         {"name":"FlyUp","bindings":[{"kind":"control","path":"Key/R"}]},
         {"name":"FlyDown","bindings":[{"kind":"control","path":"Key/C"}]}]
        """;

    private static World Load(bool wings = true)
    {
        var scene = new SceneRecords();
        string fly = wings ? ",\"FlyController\":{}" : "";
        scene.Apply(JsonDocument.Parse("""
            {"floor":{"components":{"Transform":{"Position":[0,-0.5,0],"Scale":[400,1,400]},"Collider":{"Shape":"Box"}}},
             "hero":{"components":{"Transform":{"Position":[0,60,0]},"ThirdPersonMovement":{},"JumpController":{}FLY}}}
            """.Replace("FLY", fly)).RootElement);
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

    private static void Run(World world, float seconds, string keys = "")
    {
        foreach (var key in new[] { "W", "A", "S", "D", "Space", "R", "C" }) world.Input.Now.Set($"Key/{key}", keys.Split(' ').Contains(key) ? 1 : 0);
        for (int i = 0; i < (int)MathF.Round(seconds * 60); i++) world.Step(1 / 60f);
    }

    private static Vector3 At(World world) => world.Find("hero")!.Value.GetComponent<Transform>().Position;
    private static FlyController Fly(World world) => world.Find("hero")!.Value.GetComponent<FlyController>();

    /// <summary>Сколько метров пролетела вниз за секунду: сначала полсекунды падает, потом с этими клавишами.</summary>
    private static (float Down, float Ahead) Second(World world, string keys)
    {
        Run(world, .5f);
        Run(world, .1f, "Space");                       // нажала «парить» в воздухе
        var start = At(world);
        Run(world, 1, keys);
        var way = At(world) - start;
        return (-way.Y, new Vector2(way.X, way.Z).Length());
    }

    [Fact]
    public void GlideFallsSlowerAndGoesAhead()
    {
        using var falls = Load(wings: false);
        using var glides = Load();
        var (fall, _) = Second(falls, "Space");
        var (glide, ahead) = Second(glides, "Space W");               // как в WWT: без Move пегас почти зависает
        Assert.True(Fly(glides).IsGliding);
        Assert.True(glide < fall / 2, $"{glide} vs {fall}");
        Assert.True(ahead > 5, ahead.ToString());                         // набирает GlideSpeed вперёд
    }

    [Fact]
    public void FlyUpRisesAndDiveFallsFaster()
    {
        using var up = Load();
        using var down = Load();
        using var plain = Load();
        Assert.True(Second(up, "Space R").Down < -3);                    // поднялась
        Assert.True(Second(down, "Space C").Down > Second(plain, "Space").Down + 3);
        Assert.True(Fly(down).IsDiving);
    }

    [Fact]
    public void LetGoKeepsGoingThenLands()
    {
        using var world = Load();
        Second(world, "Space");
        Run(world, .2f);                                                // отпустила
        Assert.False(Fly(world).IsGliding);
        Run(world, 8);
        Assert.True(world.Find("hero")!.Value.GetComponent<CharacterController>().IsGrounded);
    }

    /// <summary>Аниматор узнаёт о полёте: Fly, Jump Fly, Dash Down — имена её контроллера Пони из WWT.</summary>
    [Fact]
    public void AnimatorHearsAboutFlight()
    {
        using var world = Load();
        Second(world, "Space W");
        float Of(string name) => Fly(world).Animation.First(a => a.Names.Contains(name)).Value;
        Assert.Equal(1, Of("Fly"));
        Assert.True(Of("Move") > .5f);
        Run(world, .3f, "Space R");
        Assert.Equal(1, Of("Jump Fly"));
        Run(world, .3f, "Space C");
        Assert.Equal((0f, 1f), (Of("Jump Fly"), Of("Dash Down")));
        Run(world, .3f);
        Assert.Equal(0, Of("Fly"));
    }
}
