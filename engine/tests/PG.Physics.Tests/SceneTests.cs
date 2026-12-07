using System.Numerics;
using System.Text.Json;
using Friflo.Engine.ECS;
using PG.Core;
using Xunit;

namespace PG.Physics.Tests;

/// <summary>От файла сцены до физики: здесь 07.12 пряталась ошибка, которой не видели тесты самой физики.</summary>
public sealed class SceneTests
{
    private static World Load(string entities)
    {
        var scene = new SceneRecords();
        scene.Apply(JsonDocument.Parse(entities).RootElement);
        var world = new World(new GameCode());
        world.Load(scene);
        var physics = new PhysicsWorld();
        world.Physics = physics;
        foreach (var id in scene.All.Keys)
            if (world.Find(id) is { } e && BodyReader.Read(scene, id, _ => null) is { } setup) physics.Add(e, setup);
        return world;
    }

    private static Vector3 After(World world, float seconds, string id)
    {
        for (float t = 0; t < seconds; t += 1f / 60) world.Step(1f / 60);
        return world.Find(id)!.Value.GetComponent<Transform>().Position;
    }

    private static World Load(string entities, params (string Name, Vector3 At)[] balls)
    {
        var all = balls.Select(b => FormattableString.Invariant(
            $"\"{b.Name}\":{{\"components\":{{\"Transform\":{{\"Position\":[{b.At.X},{b.At.Y},{b.At.Z}]}},\"Collider\":{{\"Shape\":\"Sphere\"}},\"RigidBody\":{{}}}}}}"));
        return Load("{" + string.Join(',', all.Prepend(entities)) + "}");
    }

    [Theory]
    [InlineData(-9.98f, -3.84f)]        // её сфера
    [InlineData(9, 9)]
    [InlineData(-45, 45)]
    [InlineData(0, 0)]
    public void BallRestsAnywhereOnTerrain(float x, float z)
    {
        using var world = Load("""
            "land":{"components":{"Transform":{},"Terrain":{"Size":100,"Heights":""}}}
            """, ("ball", new(x, 3, z)));
        Assert.Equal(.5f, After(world, 3, "ball").Y, 1);
    }

    [Fact]
    public void MovedTerrainIsWhereItLooks()
    {
        using var world = Load("""
            "land":{"components":{"Transform":{"Position":[200,7,0]},"Terrain":{"Size":100,"Heights":""}}}
            """, ("ball", new(160, 12, -30)));
        Assert.Equal(7.5f, After(world, 3, "ball").Y, 1);
    }

    [Fact]
    public void ChildColliderStaysWithParentAndFolderDoesNotCount()
    {
        using var world = Load("""
            "p":{"components":{"Transform":{"Position":[30,4,0]}}},
            "floor":{"parent":"p","components":{"Transform":{"Position":[0,0,0]},"Collider":{"Shape":"Box","Size":[10,1,10]}}},
            "f":{"folder":true,"components":{}},
            "shelf":{"parent":"f","components":{"Transform":{"Position":[-30,4,0]},"Collider":{"Shape":"Box","Size":[10,1,10]}}}
            """, ("a", new(30, 8, 0)), ("b", new(-30, 8, 0)));
        Assert.Equal(5f, After(world, 3, "a").Y, 1);
        Assert.Equal(5f, After(world, 0, "b").Y, 1);
    }
}
