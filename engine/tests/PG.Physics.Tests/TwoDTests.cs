using System.Numerics;
using System.Text.Json;
using Friflo.Engine.ECS;
using PG.Core;
using Xunit;

namespace PG.Simulation.Tests;

/// <summary>Rigidbody2D и Collider2D: тело ходит только в плоскости XY и вертится только вокруг Z.</summary>
[Collection("World")]
public sealed class TwoDTests
{
    private static World Load(string entities)
    {
        var scene = new SceneRecords();
        scene.Apply(JsonDocument.Parse("{" + entities + "}").RootElement);
        var world = new World(new GameCode());
        world.Load(scene);
        var physics = new PhysicsWorld();
        world.Physics = physics;
        foreach (var id in scene.All.Keys)
            if (world.Find(id) is { } e && BodyReader.Read(scene, id, _ => null, world.Layers) is { } setup) physics.Add(e, setup);
        return world;
    }

    private static Transform After(World world, float seconds, string id)
    {
        for (float t = 0; t < seconds; t += 1f / 60) world.Step(1f / 60);
        return world.Find(id)!.Value.GetComponent<Transform>();
    }

    /// <summary>Склон повёрнут и вокруг Y: обычное тело скатилось бы и по Z, 2D-тело остаётся на Z = 0.</summary>
    private const string Slope = """
        "slope":{"components":{"Transform":{"Position":[0,0,0],"Rotation":[20,0,-25]},"Collider2D":{"Size":[40,1]}}}
        """;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void StaysInItsPlane(bool flat)
    {
        string body = flat
            ? "\"box\":{\"components\":{\"Transform\":{\"Position\":[0,4,0],\"Rotation\":[10,30,0]},\"Collider2D\":{},\"Rigidbody2D\":{}}}"
            : "\"box\":{\"components\":{\"Transform\":{\"Position\":[0,4,0],\"Rotation\":[10,30,0]},\"Collider\":{},\"RigidBody\":{}}}";
        using var world = Load(Slope + "," + body);
        var start = world.Find("box")!.Value.GetComponent<Transform>().Rotation;
        var place = After(world, 3, "box");
        Assert.True(place.Position.X > 1, $"скатился вправо-вниз: {place.Position}");
        if (flat)
        {
            Assert.InRange(place.Position.Z, -.01f, .01f);
            // поворот только вокруг Z мира: ось Z мира в осях тела та же, что при старте
            var axis = Vector3.Transform(Vector3.UnitZ, Quaternion.Inverse(place.Rotation));
            Assert.True(Vector3.Dot(axis, Vector3.Transform(Vector3.UnitZ, Quaternion.Inverse(start))) > .99f, $"{axis}");
            Assert.True(Quaternion.Dot(place.Rotation, start) is < .99f and > -.99f, "и правда повернулся, катясь");
        }
        else Assert.True(MathF.Abs(place.Position.Z) > .05f, $"обычное тело уходит из плоскости: {place.Position}");
    }

    [Fact]
    public void GravityScaleZeroFloats()
    {
        using var world = Load("\"box\":{\"components\":{\"Transform\":{\"Position\":[0,4,0]},\"Collider2D\":{},\"Rigidbody2D\":{\"GravityScale\":0}}}");
        Assert.Equal(4, After(world, 2, "box").Position.Y, 2);
    }

    [Fact]
    public void CircleRestsOnStaticFloor()
    {
        using var world = Load("""
            "floor":{"components":{"Transform":{"Position":[0,0,0]},"Collider2D":{"Size":[20,1]}}},
            "ball":{"components":{"Transform":{"Position":[0,3,0]},"Collider2D":{"Shape":"Circle"},"Rigidbody2D":{}}}
            """);
        Assert.Equal(1, After(world, 3, "ball").Position.Y, 1);
    }

    [Theory]
    [InlineData("0,0,1;1,0,1;2,0,1;3,0,1;4,0,1;", true)]
    [InlineData("0,0,1;4,0,1;", false)]
    public void BallRestsOnTilesAndFallsThroughAGap(string tiles, bool stands)
    {
        using var world = Load($$$$"""
            "tiles":{"components":{"Transform":{"Position":[-2.5,-1,0]},"Tilemap":{"Tiles":"{{{{tiles}}}}"}}},
            "ball":{"components":{"Transform":{"Position":[0,3,0]},"Collider2D":{"Shape":"Circle"},"Rigidbody2D":{}}}
            """);
        float y = After(world, 3, "ball").Position.Y;
        if (stands) Assert.Equal(.5f, y, 1);           // верх ряда плиток — на высоте 0, радиус шара 0,5
        else Assert.True(y < -3, $"в дырке между плитками шар провалился: {y}");
    }
}
