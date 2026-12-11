using System.Diagnostics;
using System.Numerics;
using Friflo.Engine.ECS;
using Xunit;
using Xunit.Abstractions;

namespace PG.Simulation.Tests;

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
        Make(new BodySetup { Shape = Shape.Land, Offset = new(-50, 0, -50), Size = new(100, 1, 100), Heights = heights });
        var low = Make(new BodySetup { Motion = Motion.Dynamic, Shape = Shape.Sphere, Position = new(-20, 8, 13) });
        var high = Make(new BodySetup { Motion = Motion.Dynamic, Shape = Shape.Sphere, Position = new(40, 12, -7) });
        Run(4);
        Assert.Equal(.5f, At(low).Y, 1);
        Assert.Equal(5.5f, At(high).Y, 1);
    }

    [Theory]
    [InlineData(129, 100)]
    [InlineData(257, 60)]
    [InlineData(20, 40)]
    public void DugLandLetsThingsFall(int n, float size)
    {
        var heights = new float[n * n];
        var land = Make(new BodySetup { Shape = Shape.Land, Offset = new(-size / 2, 0, -size / 2), Size = new(size, 1, size), Heights = heights });
        // у стыка кусков, посередине земли: яма должна достаться всем четырём
        var ball = Make(new BodySetup { Motion = Motion.Dynamic, Shape = Shape.Sphere, Position = new(0, 1, 0) });
        var far = Make(new BodySetup { Motion = Motion.Dynamic, Shape = Shape.Sphere, Position = new(size * .4f, 1, size * .4f) });
        Run(2);
        Assert.Equal(.5f, At(ball).Y, 1);
        foreach (float depth in new[] { -3f, -150f })           // вторая глубже, чем земля ждала
        {
            int low = n * 3 / 8, high = n * 5 / 8;
            for (int z = low; z <= high; z++)
                for (int x = low; x <= high; x++) heights[z * n + x] = depth;
            physics.Reshape(land, heights, low, low, high, high);
            Run(depth < -100 ? 8 : 3);
            Assert.Equal(depth + .5f, At(ball).Y, .2f);
            Assert.Equal(.5f, At(far).Y, .2f);
        }
        physics.Remove(land);
        Run(2);
        Assert.True(At(far).Y < -3);
    }

    [Fact]
    public void GroveStopsRaysAndGoesAway()
    {
        Floor();
        var grove = Make(new BodySetup { Position = new(0, -50, 0) });
        var trunk = new BodySetup { Shape = Shape.Cylinder, Size = new(1, 4, 1), Center = new(0, 2, 0) };
        bool Blocked(float x) => physics.Sweep(default, new(x, 1, -10), new(0, 0, 20), 0) is { } hit && hit.Entity.Id == grove.Id;
        physics.SetMany(grove, trunk, [new(0, 0, 0), new(8, 0, 0)]);
        Run(.1f);
        Assert.True(Blocked(0) && Blocked(8) && !Blocked(4));
        physics.SetMany(grove, trunk, [new(8, 0, 0)]);
        Run(.1f);
        Assert.True(!Blocked(0) && Blocked(8));
        grove.DeleteEntity();
        Run(.1f);
        Assert.False(Blocked(8));
    }

    [Fact]
    public void HugeStillForestCostsNothingPerFrame()
    {
        // её Forest 12.12: 500 000 стволов — физика 8,2 мс на кадр, потому что каждый кадр обходила все тела.
        // Теперь кадр обходит только подвижные: 200 000 стволов почти не удорожают шаг
        Floor();
        var box = Make(new BodySetup { Motion = Motion.Dynamic, Position = new(0, 3, 0) });
        double Step()
        {
            Run(.2f);
            var clock = Stopwatch.StartNew();
            Run(1);
            return clock.Elapsed.TotalMilliseconds / 60;
        }
        double empty = Step();
        var grove = Make(new BodySetup { Position = new(0, -50, 0) });
        var trunk = new BodySetup { Shape = Shape.Cylinder, Size = new(.5f, 4, .5f), Center = new(0, 2, 0) };
        var places = new List<Vector3>();
        for (int x = 0; x < 450; x++)
            for (int z = 0; z < 450; z++) places.Add(new(200 + x * 3, 0, z * 3));       // в стороне от ящика
        physics.SetMany(grove, trunk, places);
        double forest = Step();
        log.WriteLine($"шаг: пусто {empty:0.000} мс, с {places.Count} стволами {forest:0.000} мс");
        Assert.True(forest < empty + .5, $"{empty:0.000} → {forest:0.000} мс");
        Assert.True(At(box).Y < 1);                                   // ящик по-прежнему падает
    }

    [Fact]
    public void RayFindsNearest()
    {
        Floor();
        var e = Make(new BodySetup { Motion = Motion.Dynamic, Position = new(0, .5f, 0) });
        Run(.5f);
        var hit = physics.Sweep(default, new(0, 10, 0), new(0, -20, 0), 0)!.Value;
        Assert.Equal(e.Id, hit.Entity.Id);
        Assert.Equal(1f, hit.Point.Y, 1);
        Assert.Null(physics.Sweep(default, new(0, 10, 0), new(0, 5, 0), 0));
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

    /// <summary>Горка: квадрат 10×10, один край поднят на 4 м. По часовой стрелке, если смотреть сверху, — как в моделях Stride.</summary>
    private static readonly SolidShape Ramp = new([new(-5, 0, -5), new(5, 4, -5), new(5, 4, 5), new(-5, 0, 5)], [0, 1, 2, 0, 2, 3]);

    [Fact]
    public void StillModelIsExact()
    {
        Make(new BodySetup { Shape = Shape.Mesh, Solid = Ramp, SolidScale = new(1, .5f, 1), Position = new(0, 1, 0) });
        foreach (var (x, height) in new[] { (-4f, 1.2f), (0f, 2f), (4f, 2.8f) })
            Assert.Equal(height, physics.Sweep(default, new(x, 20, 1), new(0, -40, 0), 0)!.Value.Point.Y, 2);
        var ball = Make(new BodySetup { Motion = Motion.Dynamic, Shape = Shape.Sphere, Position = new(3, 5, 0) });
        Run(1.2f);
        Assert.True(At(ball).X < 2.5f && At(ball).Y > 1, $"{At(ball)}");        // скатывается, но не проваливается
    }

    /// <summary>Подвижной модели достаётся выпуклая оболочка: она падает, лежит и не проваливается.</summary>
    [Fact]
    public void MovingModelIsHull()
    {
        Floor();
        var pyramid = new SolidShape([new(-1, 0, -1), new(1, 0, -1), new(1, 0, 1), new(-1, 0, 1), new(0, 1, 0)], [0, 1, 4, 1, 2, 4, 2, 3, 4, 3, 0, 4, 0, 2, 1, 0, 3, 2]);
        var e = Make(new BodySetup { Motion = Motion.Dynamic, Shape = Shape.Mesh, Solid = pyramid, Position = new(0, 3, 0), SolidScale = new(1, 2, 1) });
        Run(3);
        Assert.Equal(0f, At(e).Y, 1);
        Assert.Equal(2f, physics.Sweep(default, new(0, 10, 0), new(0, -20, 0), 0)!.Value.Point.Y, 1);
        Assert.True(physics.Sweep(default, new(.9f, 10, .9f), new(0, -20, 0), 0)!.Value.Point.Y < .5f);      // угол пирамиды, а не коробки
    }

    [Theory]
    [InlineData(Motion.Static)]
    [InlineData(Motion.Dynamic)]
    public void BrokenModelBecomesBox(Motion motion)
    {
        Floor();
        Make(new BodySetup { Motion = motion, Shape = Shape.Mesh, Solid = new SolidShape([], []), Position = new(0, .5f, 0) });
        Make(new BodySetup { Motion = motion, Shape = Shape.Mesh, Solid = null, Position = new(5, .5f, 0) });
        Run(.5f);
        foreach (float x in new[] { 0f, 5f }) Assert.Equal(1f, physics.Sweep(default, new(x, 10, 0), new(0, -20, 0), 0)!.Value.Point.Y, 1);
    }

    /// <summary>Искры летят оттуда, где ударились, а не из середины предмета.</summary>
    [Fact]
    public void HitKnowsWhereAndHowHard()
    {
        Floor();
        var ball = Make(new BodySetup { Motion = Motion.Dynamic, Shape = Shape.Sphere, Position = new(3, 5.5f, -2) });
        ContactEvent? hit = null;
        for (int i = 0; i < 180 && hit is null; i++)
        {
            physics.Step(1f / 60);
            foreach (var e in physics.Contacts(ContactKind.Enter, false))
                if (e.Self == ball) hit = e;
        }
        Assert.NotNull(hit);
        Assert.True(Vector3.Distance(hit.Value.Point, new(3, 0, -2)) < .15f, $"{hit}");
        Assert.True(hit.Value.Normal.Y > .99f, $"{hit}");
        Assert.InRange(hit.Value.Speed, 8.5f, 11f);      // упал с пяти метров
    }
}
