using System.Numerics;
using System.Text.Json;
using PG.Core;
using Xunit;

namespace PG.Simulation.Tests;

/// <summary>Physics2D: лучи и круги в плоскости находят Collider2D и плитки, мимо — не находят.</summary>
[Collection("World")]
public sealed class Physics2DTests
{
    private const string Scene = """
        "ground":{"components":{"Transform":{"Position":[0,-1,0],"Scale":[10,1,1]},"Collider2D":{}}},
        "wall":{"components":{"Transform":{"Position":[3,1,0]},"Collider2D":{"Shape":"Circle"}}},
        "zone":{"components":{"Transform":{"Position":[-3,1,0]},"Collider2D":{"IsTrigger":true}}},
        "tiles":{"components":{"Transform":{"Position":[-6,0,0]},"Tilemap":{"Tiles":"0,0,0;0,1,0;"}}}
        """;

    private static World Load()
    {
        var scene = new SceneRecords();
        scene.Apply(JsonDocument.Parse("{" + Scene + "}").RootElement);
        var world = new World(new GameCode());
        World.Current = world;
        world.Load(scene);
        var physics = new PhysicsWorld();
        world.Physics = physics;
        foreach (var id in scene.All.Keys)
            if (world.Find(id) is { } entity && BodyReader.Read(scene, id, _ => null, world.Layers) is { } setup) physics.Add(entity, setup);
        world.Step(1f / 60);
        return world;
    }

    [Fact]
    public void RayDownFindsTheGroundTopWithItsNormal()
    {
        using var world = Load();
        Assert.True(Physics2D.Raycast(new Vector2(0, 3), -Vector2.UnitY, out var hit));
        Assert.Equal(-.5f, hit.Point.Y, .02f);
        Assert.Equal(3.5f, hit.Distance, .02f);
        Assert.True(hit.Normal.Y > .99f, $"{hit.Normal}");
        Assert.Equal(-1f, hit.Object.Position.Y, .01f);                 // попал в землю, её середина на −1
    }

    [Theory]
    [InlineData(0f, true)]          // прямо в круг
    [InlineData(2f, false)]         // над кругом — мимо
    public void RaySidewaysHitsTheCircleOnlyWhenAimed(float height, bool hits)
    {
        using var world = Load();
        Assert.Equal(hits, Physics2D.Raycast(new Vector2(0, 1 + height), Vector2.UnitX, out var hit, 10));
        if (hits) Assert.Equal(2.5f, hit.Point.X, .05f);
    }

    [Fact]
    public void RayIgnoresTriggersButHitsTiles()
    {
        using var world = Load();
        Assert.True(Physics2D.Raycast(new Vector2(0, 1.5f), -Vector2.UnitX, out var hit, 20));
        Assert.Equal(-5, hit.Point.X, .05f);                   // зону −3 пролетел, правый край плитки (−6 + 1)
    }

    [Theory]
    [InlineData(3f, 1f, 1)]
    [InlineData(0f, 3f, 0)]
    public void OverlapCircleAndPointFindWhoIsThere(float x, float y, int count)
    {
        using var world = Load();
        Assert.Equal(count, Physics2D.OverlapCircle(new Vector2(x, y), .3f).Count);
        Assert.Equal(count, Physics2D.OverlapPoint(new Vector2(x, y)).Count);
    }
}
