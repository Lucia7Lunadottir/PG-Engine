using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using PG.Core;
using Xunit;
using Xunit.Abstractions;

namespace PG.Navigation.Tests;

public sealed class NavTests(ITestOutputHelper output)
{
    /// <summary>Пол 40 на 40 и то, что на нём.</summary>
    private static NavGeometry Floor(float size = 40, params (Vector3 At, Vector3 Size)[] boxes)
    {
        var g = new NavGeometry();
        g.AddBox(new(size, 1, size), p => p - Vector3.UnitY * .5f);
        foreach (var (at, box) in boxes) g.AddBox(box, p => p + at);
        return g;
    }

    /// <summary>Стена поперёк с проходом справа.</summary>
    private static NavGeometry Wall() => Floor(40, (new(-5, 1.5f, 0), new(30, 3, 1)));

    private static (World World, Navigator Nav) Start(NavGeometry geometry, NavSettings? settings = null)
    {
        var code = new GameCode();
        NavComponents.AddTo(code);
        var world = World.Current = new World(code);
        var nav = new Navigator(world);
        world.Navigation = nav;
        nav.Build(geometry, settings ?? new NavSettings());
        nav.Wait();
        return (world, nav);
    }

    private static void Put(World world, string id, Vector3 at, string more = "", string component = "NavAgent")
    {
        var json = FormattableString.Invariant($"{{\"components\":{{\"Transform\":{{\"Position\":[{at.X},{at.Y + .5f},{at.Z}]}},\"{component}\":{{{more}}}}}}}");
        world.Put(id, EntityRecord.Parse(JsonDocument.Parse(json).RootElement.Clone()));
    }

    private static ref NavAgent Agent(World world, string id = "a") => ref world.Find(id)!.Value.GetComponent<NavAgent>();

    private static Vector3 At(World world, string id = "a") => world.Find(id)!.Value.GetComponent<Transform>().Position;

    private static void Run(Navigator nav, float seconds, Action? each = null)
    {
        for (float t = 0; t < seconds; t += 1f / 60)
        {
            nav.Step(1f / 60);
            each?.Invoke();
        }
    }

    [Fact]
    public void PathGoesAroundWall()
    {
        var (_, nav) = Start(Wall());
        var path = new List<Vector3>();
        Assert.True(nav.Path(new(0, 0, -5), new(0, 0, 5), path));
        Assert.True(path.Count >= 3 && path.Max(p => p.X) is > 10 and < 11.5f, string.Join(' ', path));
        Assert.NotNull(nav.Blocked(new(0, 0, -5), new(0, 0, 5)));
        Assert.Null(nav.Blocked(new(15, 0, -5), new(15, 0, 5)));
    }

    [Fact]
    public void NobodyGetsToClosedRoomButComesClose()
    {
        var (world, nav) = Start(Floor(40, (new(0, 1.5f, 5), new(6, 3, .5f)), (new(0, 1.5f, 11), new(6, 3, .5f)), (new(-3, 1.5f, 8), new(.5f, 3, 6)), (new(3, 1.5f, 8), new(.5f, 3, 6))));
        Assert.False(nav.Path(new(0, 0, -5), new(0, 0, 8), []));
        Put(world, "a", new(0, 0, -5));
        Agent(world).SetDestination(new(0, 0, 8));
        Run(nav, 8);
        Assert.True(Agent(world).Partial && Vector3.Distance(At(world), new(0, .5f, 8)) is > 2.5f and < 5, $"{At(world)}");
    }

    [Fact]
    public void AgentWalksAroundAndStops()
    {
        var (world, nav) = Start(Wall());
        Put(world, "a", new(0, 0, -5));
        Agent(world).SetDestination(new(0, 0, 5));
        float widest = 0, fastest = 0;
        Run(nav, 12, () => (widest, fastest) = (Math.Max(widest, At(world).X), Math.Max(fastest, Agent(world).Velocity.Length())));
        Assert.True(widest > 10 && fastest is > 3 and < 3.7f, $"{widest} {fastest}");
        Assert.True(Vector3.Distance(At(world) with { Y = 0 }, new(0, 0, 5)) < .7f && Agent(world).Arrived, $"{At(world)}");
        Assert.Equal(.5f, At(world).Y, .15f);           // ноги на полу
        var still = At(world);
        Run(nav, 2);
        Assert.True(Vector3.Distance(still, At(world)) < .01f);
    }

    [Fact]
    public void FollowsMovingTargetAndLosesFarOne()
    {
        var (world, nav) = Start(Wall());
        Put(world, "hero", new(0, 0, 5), "", "NavObstacle");
        Put(world, "a", new(0, 0, -5), "\"Follow\":\"hero\",\"StoppingDistance\":1.5");
        Run(nav, 10);
        Assert.True(Vector3.Distance(At(world), At(world, "hero")) < 2.5f, $"{At(world)}");
        world.Find("hero")!.Value.GetComponent<Transform>().Position = new(15, .5f, -10);
        Run(nav, 10);
        Assert.True(Vector3.Distance(At(world), At(world, "hero")) < 2.5f, $"{At(world)}");
        Put(world, "b", new(-18, 0, -18), "\"Follow\":\"hero\",\"FollowRange\":5");
        Run(nav, 3);
        Assert.True(Vector3.Distance(At(world, "b"), new(-18, .5f, -18)) < .2f);
    }

    [Fact]
    public void StepsAndSlopesAreClimbedTallBoxesAreNot()
    {
        var g = Floor(40, (new(0, .15f, 5), new(4, .3f, 4)), (new(8, .5f, 5), new(4, 1, 4)));
        g.AddBox(new(4, .2f, 10), p => Vector3.Transform(p, Quaternion.CreateFromAxisAngle(Vector3.UnitX, -.4f)) + new Vector3(-10, 1.9f, 5));
        var (_, nav) = Start(g);
        Assert.Equal(.3f, nav.Nearest(new(0, .3f, 5), 1)!.Value.Y, .25f);
        Assert.True(nav.Path(new(0, 0, -5), new(0, .3f, 5), []));
        Assert.False(nav.Path(new(0, 0, -5), new(8, 1, 5), []));
        Assert.True(nav.Path(new(-10, 0, -5), new(-10, 3, 8), []));
    }

    [Fact]
    public void WideAgentDoesNotFitInNarrowGap()
    {
        var gap = Floor(40, (new(-10.8f, 1.5f, 0), new(20, 3, 1)), (new(10.8f, 1.5f, 0), new(20, 3, 1)));
        Assert.True(Start(gap, new NavSettings(.3f)).Nav.Path(new(0, 0, -5), new(0, 0, 5), []));
        Assert.False(Start(gap, new NavSettings(1f)).Nav.Path(new(0, 0, -5), new(0, 0, 5), []));
    }

    [Fact]
    public void CrowdDoesNotStandInOnePlace()
    {
        var (world, nav) = Start(Floor());
        for (int i = 0; i < 20; i++)
        {
            Put(world, $"{i}", new(-10 + i % 5, 0, -10 + i / 5));
            Agent(world, $"{i}").SetDestination(new(8, 0, 8));
        }
        Run(nav, 15);
        var all = Enumerable.Range(0, 20).Select(i => At(world, $"{i}")).ToList();
        Assert.All(all, p => Assert.True(Vector3.Distance(p, new(8, .5f, 8)) < 6, $"{p}"));
        float closest = all.SelectMany((p, i) => all.Skip(i + 1).Select(q => Vector3.Distance(p, q))).Min();
        Assert.True(closest > .5f, $"{closest}");
    }

    [Fact]
    public void TwoMeetAndPass()
    {
        var (world, nav) = Start(Floor());
        Put(world, "a", new(-8, 0, 0));
        Put(world, "b", new(8, 0, 0));
        Agent(world).SetDestination(new(8, 0, 0));
        Agent(world, "b").SetDestination(new(-8, 0, 0));
        float closest = 100;
        Run(nav, 10, () => closest = Math.Min(closest, Vector3.Distance(At(world), At(world, "b"))));
        Assert.True(At(world).X > 7 && At(world, "b").X < -7 && closest > .5f, $"{At(world)} {At(world, "b")} {closest}");
    }

    [Fact]
    public void StopsRandomAndOffMap()
    {
        var (world, nav) = Start(Floor());
        Put(world, "a", new(0, 0, 0));
        Agent(world).SetDestination(new(10, 0, 0));
        Run(nav, 1);
        Agent(world).IsStopped = true;
        Run(nav, 1);
        var at = At(world);
        Run(nav, 1);
        Assert.True(Vector3.Distance(at, At(world)) < .01f);
        for (int i = 0; i < 30; i++) Assert.True(Vector3.Distance(Nav.Random(new(0, 0, 0), 5)!.Value, default) < 6.1f);
        Put(world, "far", new(500, 0, 0));
        Agent(world, "far").SetDestination(new(0, 0, 0));
        Run(nav, 1);
        Assert.False(Agent(world, "far").IsOnNavMesh);
        Assert.Null(Nav.Nearest(new(500, 0, 0)));
    }

    [Fact]
    public void LandAndColumns()
    {
        var g = new NavGeometry();
        var heights = new float[65 * 65];
        for (int i = 0; i < heights.Length; i++) heights[i] = MathF.Sin(i % 65 * .2f);
        g.AddLand(heights, new(64, 1, 64), p => p - new Vector3(32, 0, 32));
        g.AddColumn(new(2, 4, 2), p => p + new Vector3(0, 2, 0));
        var (_, nav) = Start(g);
        Assert.Null(nav.Blocked(new(-20, 0, 20), new(20, 0, 20)));
        Assert.NotNull(nav.Blocked(new(-10, 0, 0), new(10, 0, 0)));
        Assert.Equal(MathF.Sin(10 * .2f), nav.Nearest(new(-22, 1, 10), 1)!.Value.Y, .25f);
    }

    [Fact]
    public void EmptyWorldIsFine()
    {
        var (world, nav) = Start(new NavGeometry());
        Put(world, "a", default);
        Agent(world).SetDestination(Vector3.One);
        Run(nav, .5f);
        Assert.False(nav.Ready || Nav.Path(default, Vector3.One, []));
    }

    /// <summary>Не проверка, а замер: сколько стоит толпа.</summary>
    [Fact]
    public void ThousandAgentsFit()
    {
        var clock = Stopwatch.StartNew();
        var (world, nav) = Start(Floor(120, (new(-10, 1.5f, 0), new(80, 3, 1)), (new(20, 1.5f, 20), new(40, 3, 1))));
        output.WriteLine($"карта 120 на 120 м: {clock.ElapsedMilliseconds} мс");
        for (int i = 0; i < 1000; i++)
        {
            Put(world, $"{i}", new(-50 + i % 40 * 1.5f, 0, -50 + i / 40 * 1.5f));
            Agent(world, $"{i}").SetDestination(new(40, 0, 50));
        }
        Run(nav, 1);
        clock.Restart();
        Run(nav, 2);
        double ms = clock.Elapsed.TotalMilliseconds / 120;
        output.WriteLine($"1000 агентов: {ms:0.00} мс на кадр, потоков {Jobs.Threads}");
        Assert.True(ms < 60);
    }

    /// <summary>Её случай 08.12: двести с лишним гонятся за шариком, который катится по земле.</summary>
    [Fact]
    public void CrowdChasesRollingBall()
    {
        const float Size = 200;
        var land = new NavGeometry();
        var heights = new float[129 * 129];
        for (int i = 0; i < heights.Length; i++) heights[i] = MathF.Sin(i % 129 * .15f) * 1.2f + MathF.Cos(i / 129 * .11f);
        land.AddLand(heights, new(Size, 1, Size), p => p - new Vector3(Size / 2, 0, Size / 2));
        for (int i = 0; i < 60; i++) land.AddBox(new(3, 8, 3), p => p + new Vector3(-80 + i % 10 * 17, 2, -60 + i / 10 * 24));
        var clock = Stopwatch.StartNew();
        var (world, nav) = Start(land);
        output.WriteLine($"карта земли {Size} на {Size} м: {clock.ElapsedMilliseconds} мс");
        Put(world, "ball", new(0, 1, 0), "", "NavObstacle");
        for (int i = 0; i < 250; i++) Put(world, $"{i}", new(-90 + i % 25 * 1.5f, 1, -90 + i / 25 * 1.5f), "\"Follow\":\"ball\"");
        Run(nav, 1);
        double worst = 0, sum = 0;
        var all = new List<double>();
        for (int f = 0; f < 300; f++)
        {
            world.Find("ball")!.Value.GetComponent<Transform>().Position = new(MathF.Sin(f * .01f) * 80, 1, MathF.Cos(f * .013f) * 80);
            clock.Restart();
            nav.Step(1f / 60);
            worst = Math.Max(worst, clock.Elapsed.TotalMilliseconds);
            sum += clock.Elapsed.TotalMilliseconds;
            all.Add(clock.Elapsed.TotalMilliseconds);
        }
        all.Sort();
        output.WriteLine($"250 за шариком: {sum / 300:0.00} мс на кадр, худший {worst:0.0}, 95% быстрее {all[285]:0.0}, 99% — {all[297]:0.0}");
        Assert.True(sum / 300 < 12, $"{sum / 300}");
        // никого не забыли: все побежали
        for (int i = 0; i < 250; i++) Assert.True(Vector3.Distance(At(world, $"{i}"), new(-90 + i % 25 * 1.5f, 1.5f, -90 + i / 25 * 1.5f)) > 3, $"{i}");
    }

    [Fact]
    public void A_baked_map_walks_the_same_paths_after_loading()
    {
        var built = NavMap.Build(Wall(), new NavSettings(), 2, CancellationToken.None)!;
        var file = Path.Combine(Path.GetTempPath(), $"pg-nav-{Guid.NewGuid():N}.pgnav");
        try
        {
            built.Save(file);
            var loaded = NavMap.Load(file)!;
            List<Vector3> before = [], after = [];
            Assert.True(built.Path(new(-10, 0, -5), new(-10, 0, 5), before));
            Assert.True(loaded.Path(new(-10, 0, -5), new(-10, 0, 5), after));
            Assert.Equal(before, after);                    // обход стены справа — тот же
            Assert.Equal(built.Triangles(), loaded.Triangles());
            Assert.Null(NavMap.Load(file + ".нет"));
        }
        finally
        {
            File.Delete(file);
        }
    }
}
