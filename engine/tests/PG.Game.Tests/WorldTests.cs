using System.Numerics;
using System.Text.Json;
using PG.Core;
using Xunit;

namespace PG.Game.Tests;

public struct Mover : IComponent
{
    public float Speed;
    public int Steps;
    public bool Stopped;
    public Vector3 Way;

    public Mover() => Speed = 3f;
}

public struct Bomb : IComponent;

public static class TestSystems
{
    public static int Ticks;

    [System(Order = 5)]
    public static void Move(ref Transform t, in Mover mover, in Time time)
    {
        if (!mover.Stopped) t.Position += mover.Way * mover.Speed * time.Delta;
    }

    [System]
    public static void Count(ref Mover mover) => mover.Steps++;

    [System]
    public static void Tick(in Time time) => Ticks++;

    [System]
    public static void Explode(ref Bomb bomb) => throw new InvalidOperationException("бум");
}

public class WorldTests
{
    private static World Build(string entities, List<string>? failures = null)
    {
        var scene = new SceneRecords();
        scene.Apply(JsonDocument.Parse(entities).RootElement);
        var code = GameCode.Load(typeof(WorldTests).Assembly);
        var world = new World(code);
        world.Failed += (name, e) => failures?.Add($"{name}: {e.Message}");
        world.Load(scene);
        return world;
    }

    private const string Walker = """{"Transform":{"Position":[1,2,3]},"Mover":{"Speed":2,"Way":[1,0,0]}}""";

    [Fact]
    public void SystemMovesOnlyMatchingEntities()
    {
        using var world = Build("""{"a":{"components":""" + Walker + """},"b":{"components":{"Transform":{"Position":[1,2,3]}}}}""");
        world.Step(.5f);
        Assert.Equal(new Vector3(2, 2, 3), world.Find("a")!.Value.GetComponent<Transform>().Position);
        Assert.Equal(new Vector3(1, 2, 3), world.Find("b")!.Value.GetComponent<Transform>().Position);
        Assert.Equal(1, world.Find("a")!.Value.GetComponent<Mover>().Steps);
    }

    [Fact]
    public void ActiveAnswersRightAfterSetActive()
    {
        // её 12.12: SetActive(!IsActive) → Branch(IsActive) шёл наоборот: выключение — в конце кадра, а спросили сразу
        using var world = Build("""{"a":{"components":""" + Walker + "}}");
        World.Current = world;
        var switched = new List<(string, bool)>();
        world.ActiveAsked += (id, on) => switched.Add((id, on));
        var panel = new ObjectLink(world.Find("a")!.Value);
        Assert.True(panel.Active);
        panel.SetActive(!panel.Active);
        Assert.False(panel.Active);                                  // сразу, как activeSelf в Unity
        panel.SetActive(true);
        Assert.True(panel.Active);                                   // последняя просьба
        world.Step(.1f);
        Assert.Equal([("a", false), ("a", true)], switched);         // сделано в конце кадра, по порядку
        Assert.True(panel.Active);                                   // а дальше — как есть у объекта
        World.Current = null;
    }

    [Fact]
    public void MissingFieldsKeepCodeDefaults()
    {
        using var world = Build("""{"a":{"components":{"Transform":{},"Mover":{}}}}""");
        Assert.Equal(3f, world.Find("a")!.Value.GetComponent<Mover>().Speed);
    }

    [Fact]
    public void InactiveAndFoldersAreNotInGame()
    {
        using var world = Build("""{"f":{"active":false,"components":{}},"a":{"parent":"f","components":""" + Walker + "}}");
        Assert.Null(world.Find("a"));
        Assert.Null(world.Find("f"));
    }

    [Fact]
    public void BrokenSystemIsReportedOnceAndOthersContinue()
    {
        var failures = new List<string>();
        using var world = Build("""{"a":{"components":""" + Walker + """},"b":{"components":{"Transform":{},"Bomb":{}}}}""", failures);
        world.Step(.5f);
        world.Step(.5f);
        Assert.Single(failures);
        Assert.Contains("TestSystems.Explode", failures[0]);
        Assert.Equal(3f, world.Find("a")!.Value.GetComponent<Transform>().Position.X);
    }

    [Fact]
    public void SystemWithoutComponentsRunsOncePerFrame()
    {
        TestSystems.Ticks = 0;
        using var world = Build("{}");
        world.Step(.1f);
        world.Step(.1f);
        Assert.Equal(2, TestSystems.Ticks);
    }

    [Fact]
    public void ManyEntitiesNoGarbage()
    {
        var all = string.Join(',', Enumerable.Range(0, 20_000).Select(i => $"\"{i}\":{{\"components\":{Walker}}}"));
        using var world = Build("{" + all + "}");
        for (int i = 0; i < 50; i++) world.Step(.01f);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++) world.Step(.01f);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 4096);
        Assert.All(world.Entities(), e => Assert.Equal(4f, e.Entity.GetComponent<Transform>().Position.X, 2));
    }

    private static EntityRecord Record(string components) =>
        EntityRecord.Parse(JsonDocument.Parse($$"""{"components":{{components}}}""").RootElement);

    [Fact]
    public void LiveEditChangesOnlyWhatWasEdited()
    {
        using var world = Build("{}");
        world.Put("a", Record(Walker));
        world.Step(1f);                                             // уехал в x = 3
        world.Put("a", Record(Walker.Replace("\"Speed\":2", "\"Speed\":5")));
        var entity = world.Find("a")!.Value;
        Assert.Equal(5f, entity.GetComponent<Mover>().Speed);
        Assert.Equal(3f, entity.GetComponent<Transform>().Position.X);
        world.Put("a", Record(Walker.Replace("[1,2,3]", "[9,2,3]")));   // а место подвинули нарочно
        Assert.Equal(9f, entity.GetComponent<Transform>().Position.X);
        world.Put("a", Record("""{"Transform":{"Position":[9,2,3]}}"""));
        Assert.False(entity.HasComponent<Mover>());
        world.Put("a", null);
        Assert.Null(world.Find("a"));
        world.Step(.1f);
        world.Put("a", Record(Walker));
        Assert.True(world.Find("a")!.Value.HasComponent<Mover>());
    }
}

public class PrefabCopiesTests
{
    private static EntityRecord Bullet() => EntityRecord.Parse(JsonDocument.Parse("""{"name":"Bullet","components":{"Transform":{},"Mover":{}}}""").RootElement);

    private static World Build()
    {
        var world = World.Current = new World(GameCode.Load(typeof(WorldTests).Assembly));
        var record = Bullet();
        world.Spawning += orders => { for (int i = 0; i < orders.Count; i++) world.Put(orders[i].Id, record); };
        return world;
    }

    /// <summary>Копия служит второй раз, но ссылка на прошлую пулю новую не трогает.</summary>
    [Fact]
    public void OldLinkDoesNotSeeNewLife()
    {
        using var world = Build();
        var prefab = new PrefabLink("Bullet.pgprefab");
        var first = prefab.Instantiate(Vector3.Zero);
        Assert.False(first.Exists);
        world.Step(.01f);
        Assert.True(first.Exists);
        first.Destroy();
        first.Destroy();
        world.Step(.01f);
        Assert.False(first.Exists);
        var second = prefab.Instantiate(Vector3.Zero);
        var third = prefab.Instantiate(Vector3.Zero);
        world.Step(.01f);
        Assert.True(second.Exists && third.Exists && !first.Exists);
        first.Destroy();
        world.Step(.01f);
        Assert.True(second.Exists && third.Exists);
        Assert.Equal(2, world.Entities().Count());
    }

    [Fact]
    public void ShootingMakesNoGarbage()
    {
        using var world = Build();
        var prefab = new PrefabLink("Bullet.pgprefab");
        long Cost(int frames)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < frames; i++)
            {
                var bullet = prefab.Instantiate(Vector3.Zero);
                world.Step(.01f);
                bullet.Destroy();
                world.Step(.01f);
            }
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
        long Quiet(int frames)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < frames * 2; i++) world.Step(.01f);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
        Cost(300);
        Quiet(300);
        long extra = (Cost(1000) - Quiet(1000)) / 1000;
        Assert.True(extra < 16, $"{extra} байт на выстрел");
    }
}
