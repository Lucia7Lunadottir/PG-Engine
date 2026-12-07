using System.Diagnostics;
using System.Numerics;
using Friflo.Engine.ECS;
using Xunit;
using Xunit.Abstractions;

namespace PG.Physics.Tests;

public sealed class PhysicsTests(ITestOutputHelper log) : IDisposable
{
    private readonly EntityStore store = new();
    private readonly PhysicsWorld physics = new();

    public void Dispose() => physics.Dispose();

    private Entity Make(BodySetup setup)
    {
        var e = store.CreateEntity();
        e.AddComponent(new Transform { Position = setup.Position, Rotation = setup.Rotation, Scale = Vector3.One });
        physics.Add(e, setup);
        return e;
    }

    private Entity Floor(float y = -.5f) => Make(new BodySetup { Position = new(0, y, 0), Size = new(200, 1, 200) });

    private static Vector3 At(Entity e) => e.GetComponent<Transform>().Position;

    private void Run(float seconds, float frame = 1f / 60f, Action? each = null)
    {
        for (float t = 0; t < seconds; t += frame)
        {
            each?.Invoke();
            physics.Step(frame);
        }
    }

    [Theory]
    [InlineData(Shape.Sphere, 1f, .5f)]
    [InlineData(Shape.Box, 1f, .5f)]
    [InlineData(Shape.Capsule, 2f, 1f)]
    public void FallsAndRests(Shape shape, float height, float rest)
    {
        Floor();
        var e = Make(new BodySetup { Motion = Motion.Dynamic, Shape = shape, Position = new(0, 5, 0), Size = new(1, height, 1), LockRotation = true });
        Run(3);
        Assert.Equal(rest, At(e).Y, 1);
        Assert.InRange(e.GetComponent<Velocity>().Linear.Length(), 0, .05f);
    }

    [Theory]
    [InlineData(1f / 30f)]
    [InlineData(1f / 60f)]
    [InlineData(1f / 144f)]
    public void FallsTheSameAtAnyFrameRate(float frame)
    {
        var e = Make(new BodySetup { Motion = Motion.Dynamic, Shape = Shape.Sphere, Position = new(0, 100, 0) });
        Run(1, frame);
        Assert.InRange(At(e).Y, 94.5f, 95.8f);      // 100 - g/2
    }

    [Fact]
    public void FastBallDoesNotFlyThroughThinFloor()
    {
        Make(new BodySetup { Size = new(10, .02f, 10) });
        var e = Make(new BodySetup { Motion = Motion.Dynamic, Shape = Shape.Sphere, Position = new(0, 20, 0), Size = new(.3f) });
        e.GetComponent<Velocity>().Linear = new(0, -80, 0);
        Run(1);
        Assert.True(At(e).Y > 0, $"{At(e)}");
    }

    [Fact]
    public void HeavyPushesLightAndLightDoesNotMoveStatic()
    {
        Floor();
        var wall = Make(new BodySetup { Position = new(5, 1, 0), Size = new(1, 2, 4) });
        var e = Make(new BodySetup { Motion = Motion.Dynamic, Position = new(0, .5f, 0) });
        Run(2, each: () => e.GetComponent<Velocity>().Linear = new Vector3(6, e.GetComponent<Velocity>().Linear.Y, 0));
        Assert.Equal(4f, At(e).X, 1);               // упёрся в стену
        Assert.Equal(new Vector3(5, 1, 0), At(wall));
    }

    [Fact]
    public void GameCanTeleportBody()
    {
        Floor();
        var e = Make(new BodySetup { Motion = Motion.Dynamic, Position = new(0, .5f, 0) });
        Run(.5f);
        e.GetComponent<Transform>().Position = new(30, 3, 0);
        Run(2);
        Assert.Equal(30f, At(e).X, 1);
        Assert.Equal(.5f, At(e).Y, 1);
    }

    [Fact]
    public void KinematicPlatformCarriesAndPushes()
    {
        Floor();
        var pusher = Make(new BodySetup { Motion = Motion.Kinematic, Position = new(-3, .5f, 0) });
        var e = Make(new BodySetup { Motion = Motion.Dynamic, Position = new(0, .5f, 0) });
        Run(2, each: () => pusher.GetComponent<Transform>().Position += new Vector3(3f / 60f, 0, 0));
        Assert.Equal(3f, At(pusher).X, 1);
        Assert.True(At(e).X > 3.8f, $"{At(e)}");
    }

    [Fact]
    public void TouchLastsOneFrameAndTriggerDoesNotStop()
    {
        var zone = Make(new BodySetup { Sensor = true, Position = new(0, 2, 0), Size = new(4, 1, 4) });
        Floor();
        var e = Make(new BodySetup { Motion = Motion.Dynamic, Shape = Shape.Sphere, Position = new(0, 6, 0) });
        int zoneTouches = 0, hits = 0;
        Run(2, each: () =>
        {
            if (zone.HasComponent<Touched>())
            {
                zoneTouches++;
                Assert.True(zone.GetComponent<Touched>().Trigger);
                Assert.Equal(e.Id, zone.GetComponent<Touched>().Other.Id);
            }
            if (e.HasComponent<Touched>() && !e.GetComponent<Touched>().Trigger) hits++;
        });
        Assert.Equal(1, zoneTouches);
        Assert.InRange(hits, 1, 3);
        Assert.Equal(.5f, At(e).Y, 1);              // прошёл сквозь зону до пола
    }

    [Fact]
    public void LandHoldsAndHasHills()
    {
        const int n = 129;
        var heights = new float[n * n];
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++) heights[z * n + x] = x > 96 ? 5 : 0;        // справа (x > 25 м) — плато
        // земля у Box3D начинается в углу, а не в середине
        Make(new BodySetup { Shape = Shape.Land, Position = new(-50, 0, -50), Size = new(100, 1, 100), Heights = heights });
        var low = Make(new BodySetup { Motion = Motion.Dynamic, Shape = Shape.Sphere, Position = new(-20, 8, 13) });
        var high = Make(new BodySetup { Motion = Motion.Dynamic, Shape = Shape.Sphere, Position = new(40, 12, -7) });
        Run(4);
        Assert.Equal(.5f, At(low).Y, 1);
        Assert.Equal(5.5f, At(high).Y, 1);
    }

    [Fact]
    public void RayFindsNearest()
    {
        Floor();
        var e = Make(new BodySetup { Motion = Motion.Dynamic, Position = new(0, .5f, 0) });
        Run(.5f);
        var hit = physics.Ray(new(0, 10, 0), new(0, -20, 0))!.Value;
        Assert.Equal(e.Id, hit.Entity.Id);
        Assert.Equal(1f, hit.Point.Y, 1);
        Assert.Null(physics.Ray(new(0, 10, 0), new(0, 5, 0)));
    }

    [Fact]
    public void RemovingEntitiesIsSafe()
    {
        Floor();
        var list = Enumerable.Range(0, 50).Select(i => Make(new BodySetup { Motion = Motion.Dynamic, Position = new(i % 5, 1 + i, 0) })).ToList();
        Run(.5f);
        for (int i = 0; i < 50; i += 2) list[i].DeleteEntity();
        physics.Remove(list[1]);
        Run(1);
        Assert.True(At(list[3]).Y < 5);
    }

    [Fact]
    public void ThousandsOfBodies()
    {
        Floor();
        for (int i = 0; i < 2000; i++) Make(new BodySetup { Motion = Motion.Dynamic, Position = new(i % 20 * 1.1f, 1 + i / 400 * 1.1f, i / 20 % 20 * 1.1f) });
        Run(.5f);
        long before = GC.GetAllocatedBytesForCurrentThread();
        var clock = Stopwatch.StartNew();
        Run(1);
        double ms = clock.Elapsed.TotalMilliseconds / 60;
        log.WriteLine($"2000 ящиков: {ms:F2} мс на кадр, мусор {GC.GetAllocatedBytesForCurrentThread() - before}");
        Assert.True(ms < 16, $"{ms}");
    }
}
