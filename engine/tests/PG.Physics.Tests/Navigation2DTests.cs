using System.Numerics;
using System.Text.Json;
using PG.Core;
using PG.Navigation.Flat;
using Xunit;

namespace PG.Simulation.Tests;

/// <summary>2D-навигация целиком: физика, готовый герой 2D и навигатор — враг сам доходит до героя.</summary>
[Collection("World")]
public sealed class Navigation2DTests
{
    private const float Frame = 1f / 60;

    private sealed class Game : IDisposable
    {
        public readonly World World;
        public readonly Navigator2D Navigator;

        public Game(string entities, params FlatShape[] solid)
        {
            var scene = new SceneRecords();
            scene.Apply(JsonDocument.Parse("{" + entities + "}").RootElement);
            var code = new GameCode();
            Movement2DComponents.AddTo(code);
            NavAgent2DComponents.AddTo(code);
            World = new World(code);
            World.Current = World;
            World.Load(scene);
            var physics = new PhysicsWorld();
            World.Physics = physics;
            foreach (var id in scene.All.Keys)
                if (World.Find(id) is { } entity && BodyReader.Read(scene, id, _ => null, World.Layers) is { } setup) physics.Add(entity, setup);
            World.Navigation2D = Navigator = new Navigator2D(World);
            Navigator.Build(solid, new Vector2(-12, -4), new Vector2(12, 4));
            Navigator.Wait();
        }

        public Vector3 At(string id) => World.Find(id)!.Value.GetComponent<Transform>().Position;

        public void Dispose() => World.Dispose();
    }

    private static string Ground(string id, float x, float y, float width, float height) => string.Create(System.Globalization.CultureInfo.InvariantCulture,
        $$$$"""
        "{{{{id}}}}":{"components":{"Transform":{"Position":[{{{{x}}}},{{{{y}}}},0]},"Collider2D":{"Size":[{{{{width}}}},{{{{height}}}}]}}}
        """);

    private static FlatBox Box(float x, float y, float width, float height) =>
        new(new Vector3(x, y, 0), Quaternion.Identity, new Vector3(width / 2, height / 2, 1), 0);

    private const string Hero = """
        "hero":{"components":{"Transform":{"Position":[4.25,-1.9,0],"Scale":[0.8,1.2,1]},"Collider2D":{"Friction":0},"Rigidbody2D":{"FreezeRotation":true},"PlatformerMovement2D":{}}}
        """;

    private const string Enemy = """
        "enemy":{"components":{"Transform":{"Position":[-4.25,-1.9,0],"Scale":[0.8,1.2,1]},"Collider2D":{"Friction":0},"Rigidbody2D":{"FreezeRotation":true},"PlatformerMovement2D":{"Speed":4},"NavAgent2D":{"Follow":"hero"}}}
        """;

    [Fact]
    public void EnemyJumpsOverTheGap()
    {
        using var game = new Game(Ground("left", -5.25f, -3, 8, 1) + "," + Ground("right", 5.25f, -3, 8, 1) + "," + Hero + "," + Enemy,
                                  Box(-5.25f, -3, 8, 1), Box(5.25f, -3, 8, 1));
        game.World.Step(Frame);
        game.Navigator.Step(Frame);
        game.Navigator.Wait();                      // граф прыжков считается в фоне; здесь время идёт быстрее настоящего
        for (float time = 0; time < 6; time += Frame)
        {
            game.World.Step(Frame);
            game.Navigator.Step(Frame);
        }
        Assert.True(game.At("enemy").X > 1.25f, $"{game.At("enemy")}");
    }
}
