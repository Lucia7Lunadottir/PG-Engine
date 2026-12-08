using System.Numerics;
using System.Text.Json;
using Friflo.Engine.ECS;
using PG.Core;
using Xunit;

namespace PG.Simulation.Tests;

/// <summary>От файла сцены до физики: здесь 07.12 пряталась ошибка, которой не видели тесты самой физики.</summary>
[Collection("World")]         // World.Current один на всех: вместе эти тесты мешали бы друг другу
public sealed class SceneTests
{
    private static World Load(string entities, LayerSet? layers = null)
    {
        var scene = new SceneRecords();
        scene.Apply(JsonDocument.Parse(entities).RootElement);
        var world = new World(new GameCode());
        world.Layers = layers ?? world.Layers;
        world.Load(scene);
        var physics = new PhysicsWorld();
        world.Physics = physics;
        foreach (var id in scene.All.Keys)
            if (world.Find(id) is { } e && BodyReader.Read(scene, id, _ => null, world.Layers) is { } setup) physics.Add(e, setup);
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

    /// <summary>Шарик падает рядом с углом: у коробки он на крыше, у цилиндра угла нет.</summary>
    [Theory]
    [InlineData("Box", true)]
    [InlineData("Cylinder", false)]
    public void CylinderHasNoCorners(string shape, bool lands)
    {
        using var world = Load("""
            {"p":{"components":{"Transform":{"Position":[0,1,0],"Scale":[4,2,4]},"Collider":{"Shape":"SHAPE"}}},
            "ball":{"components":{"Transform":{"Position":[1.75,5,1.75],"Scale":[0.2,0.2,0.2]},"Collider":{"Shape":"Sphere"},"RigidBody":{}}},
            "top":{"components":{"Transform":{"Position":[0,5,0],"Scale":[0.2,0.2,0.2]},"Collider":{"Shape":"Sphere"},"RigidBody":{}}}}
            """.Replace("SHAPE", shape));
        Assert.Equal(lands, After(world, 1.5f, "ball").Y > 1.9f);
        Assert.Equal(2.1f, world.Find("top")!.Value.GetComponent<Transform>().Position.Y, 1);       // а крыша плоская у обоих
    }

    [Fact]
    public void CylinderStandsOnEndAndRollsOnSide()
    {
        using var world = Load("""
            {"land":{"components":{"Transform":{},"Terrain":{"Size":100,"Heights":""}}},
            "stands":{"components":{"Transform":{"Position":[-5,1,0],"Scale":[1,2,1]},"Collider":{"Shape":"Cylinder"},"RigidBody":{}}},
            "rolls":{"components":{"Transform":{"Position":[5,0.5,0],"Rotation":[90,0,0],"Scale":[1,2,1]},"Collider":{"Shape":"Cylinder"},"RigidBody":{}}}}
            """);
        After(world, .5f, "rolls");
        world.Find("rolls")!.Value.GetComponent<Velocity>().Linear = new(3, 0, 0);
        Assert.True(After(world, 1.5f, "rolls").X > 7, "не катится");
        Assert.Equal(1, world.Find("stands")!.Value.GetComponent<Transform>().Position.Y, 1);
    }

    // --- касания, лучи, удаление ------------------------------------------------------------------------
    private const string ZoneAndFloor = """
        "zone":{"name":"Zone","components":{"Transform":{"Position":[0,4,0],"Scale":[4,1,4]},"Collider":{"IsTrigger":true}}},
        "floor":{"name":"Floor","components":{"Transform":{"Position":[0,-0.5,0],"Scale":[20,1,20]},"Collider":{}}}
        """;

    [Fact]
    public void EnterStayExit()
    {
        using var world = Load(ZoneAndFloor, ("ball", new(0, 8, 0)));
        var ball = world.Find("ball")!.Value;
        var log = new List<string>();
        for (int i = 0; i < 400; i++)
        {
            world.Step(1f / 240);                   // физика реже кадров: событие не должно прийти дважды
            foreach (var trigger in new[] { true, false })
                foreach (var kind in Enum.GetValues<ContactKind>())
                    foreach (var e in world.Physics!.Contacts(kind, trigger).Where(e => e.Self == ball))
                        if (kind != ContactKind.Stay || log.LastOrDefault() != $"{trigger}{kind}") log.Add($"{trigger}{kind}");
        }
        var events = log.Where(x => !x.EndsWith("Stay")).ToList();
        Assert.Equal(["TrueEnter", "TrueExit", "FalseEnter"], events.Take(3));
        Assert.Contains("TrueStay", log);
        Assert.Equal("FalseStay", log[^1]);         // лежит на полу
    }

    [Fact]
    public void RaysFromGameCode()
    {
        using var world = World.Current = Load(ZoneAndFloor, ("ball", new(0, 1, 0)));
        Assert.True(Physics.Raycast(new(0, 10, 0), -Vector3.UnitY * 7, out var hit));       // зону луч не замечает
        Assert.Equal(("8,5", true), (hit.Distance.ToString("0.0", new System.Globalization.CultureInfo("ru")), hit.Normal.Y > .9f));
        Assert.True(Physics.Raycast(new(0, 10, 0), -Vector3.UnitY, out hit, 100, new ObjectLink("ball")));
        Assert.Equal(("Floor", 10f), (hit.Object.Name, MathF.Round(hit.Distance, 2)));
        Assert.False(Physics.Raycast(new(0, 10, 0), -Vector3.UnitY, 5));
        Assert.False(Physics.Raycast(default, default, out _));
        Assert.True(Physics.SphereCast(new(.8f, 10, 0), .5f, -Vector3.UnitY, out hit) && hit.Distance < 9);
        Assert.Equal(2, Physics.OverlapSphere(new(0, .5f, 0), 1).Count);
        Assert.False(Physics.CheckSphere(new(50, 50, 50), 3));
        World.Current = null;
        Assert.False(Physics.Raycast(new(0, 10, 0), -Vector3.UnitY));
    }

    [Fact]
    public void DestroyedObjectLeavesWithChildrenAndContacts()
    {
        using var world = World.Current = Load("""
            "floor":{"name":"Floor","components":{"Transform":{"Position":[0,-0.5,0],"Scale":[20,1,20]},"Collider":{}}},
            "kid":{"parent":"ball","components":{"Transform":{}}}
            """, ("ball", new(0, .5f, 0)));
        After(world, .5f, "ball");
        var gone = new List<string>();
        world.Destroyed += gone.AddRange;
        var link = new ObjectLink("ball");
        link.Destroy();
        link.Destroy();
        Assert.True(link.Exists);                   // исчезнет в конце кадра
        int exits = 0;
        for (int i = 0; i < 10; i++)
        {
            world.Step(1f / 60);
            exits += world.Physics!.Contacts(ContactKind.Exit, false).Count(e => e.Self == world.Find("floor"));
        }
        Assert.Equal(["ball", "kid"], gone);
        Assert.Equal((1, false), (exits, link.Exists));
        Assert.False(Physics.CheckSphere(new(0, .5f, 0), .3f));
        // номер удалённого достаётся новому объекту: физика не должна перепутать
        world.Put("new", EntityRecord.Parse(JsonDocument.Parse("""{"components":{"Transform":{"Position":[0,3,0]}}}""").RootElement));
        ((PhysicsWorld)world.Physics!).Add(world.Find("new")!.Value, new BodySetup { Motion = Motion.Dynamic, Position = new(0, 3, 0) });
        Assert.Equal(.5f, After(world, 2, "new").Y, 1);
        World.Current = null;
    }

    private const string Layered = """
        {"floor":{"name":"Floor","layer":"Ground","components":{"Transform":{"Position":[0,-0.5,0],"Scale":[20,1,20]},"Collider":{}}},
         "ghost":{"name":"Ghost","layer":"Ghost","tags":["Enemy","Boss"],"order":2,"components":{"Transform":{"Position":[0,3,0]},"Collider":{},"RigidBody":{}}},
         "pony":{"name":"Pony","layer":"Pony","tags":["Enemy"],"order":1,"components":{"Transform":{"Position":[5,3,0]},"Collider":{},"RigidBody":{}}}}
        """;

    [Fact]
    public void LayersChooseWhoCollides()
    {
        var layers = new LayerSet(["Ground", "Ghost", "Pony"], [("Ghost", "Ground"), ("нет", "Ground")]);
        using var world = World.Current = Load(Layered, layers);
        Assert.Equal(.5f, After(world, 2, "pony").Y, 1);
        Assert.True(After(world, 0, "ghost").Y < -5);           // сквозь пол
        Assert.Equal(new Layer("Pony"), new ObjectLink("pony").Layer);
        Assert.Equal(["Pony", "Ghost"], new Tag("Enemy").FindAll().Select(l => l.Name));
        Assert.Equal("Ghost", new Tag("Boss").Find().Name);
        Assert.False(new Tag("Nobody").Find().Exists);
        Assert.True(new ObjectLink("ghost").HasTag(new Tag("Boss")) && !new ObjectLink("pony").HasTag(new Tag("Boss")));
        Assert.Equal(["Default", "Ground", "Ghost"], Layer.AllExcept(new Layer("Pony")).Select(l => l.Name));
        World.Current = null;
    }

    [Fact]
    public void RaySeesOnlyItsLayers()
    {
        using var world = World.Current = Load(Layered, new LayerSet(["Ground", "Ghost", "Pony"], []));
        var (from, down) = (new Vector3(5, 10, 0), -Vector3.UnitY);
        Assert.True(Physics.Raycast(from, down, out var hit, 50) && hit.Object.Name == "Pony");
        Assert.True(Physics.Raycast(from, down, out hit, 50, new Layer("Ground")) && hit.Object.Name == "Floor");
        Assert.True(Physics.Raycast(from, down, out hit, 50, new Layer("Pony"), new Layer("Ground")) && hit.Object.Name == "Pony");
        Assert.True(Physics.Raycast(from, down, out hit, 50, new ObjectLink("pony"), new Layer("Pony"), new Layer("Ground")) && hit.Object.Name == "Floor");
        Assert.False(Physics.Raycast(from, down, out hit, 50, new Layer("Ghost")));
        Assert.False(Physics.Raycast(from, down, out hit, 50, new Layer("Опечатка")));
        Assert.Single(Physics.OverlapSphere(new(5, 3, 0), 1, new Layer("Pony")));
        Assert.Empty(Physics.OverlapSphere(new(5, 3, 0), 1, new Layer("Ghost")));
        World.Current = null;
    }

    /// <summary>Игра со стрельбой: тела появляются и исчезают, а место занимают одно и то же.</summary>
    [Fact]
    public void RemovedBodiesGiveTheirPlaceBack()
    {
        using var world = Load("""{"floor":{"components":{"Transform":{"Scale":[20,1,20]},"Collider":{}}}}""");
        var physics = (PhysicsWorld)world.Physics!;
        for (int i = 0; i < 200; i++)
        {
            var bullet = world.Store.CreateEntity();
            bullet.AddComponent(new Transform { Position = new(0, 1, 0), Rotation = Quaternion.Identity, Scale = Vector3.One });
            physics.Add(bullet, new BodySetup { Shape = Shape.Sphere, Motion = Motion.Dynamic, Position = new(0, .9f, 0) });
            world.Step(1f / 60);
            Assert.NotEmpty(physics.Contacts(ContactKind.Stay, false));
            physics.Remove(bullet);
            bullet.DeleteEntity();
            world.Step(1f / 60);
            Assert.Equal(2, physics.Contacts(ContactKind.Exit, false).Count);
        }
        Assert.True(physics.Places < 6, $"{physics.Places}");
    }

    /// <summary>Лежащие предметы сборщику мусора работы не дают.</summary>
    [Fact]
    public void RestingWorldMakesNoGarbage()
    {
        using var world = Load("""
            "floor":{"components":{"Transform":{"Scale":[20,1,20]},"Collider":{}}}
            """, ("a", new(0, 1, 0)), ("b", new(3, 1, 0)));
        var physics = world.Physics!;
        for (int i = 0; i < 300; i++) physics.Step(1f / 60);
        long Cost(int frames)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < frames; i++)
            {
                physics.Step(1f / 60);
                _ = physics.Contacts(ContactKind.Enter, false).Count + physics.Contacts(ContactKind.Stay, false).Count;
            }
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
        Cost(50);
        Assert.Equal(0, Cost(200));
    }
}
