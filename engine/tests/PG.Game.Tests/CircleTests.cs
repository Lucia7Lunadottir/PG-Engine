using System.Numerics;
using PG;
using Xunit;

namespace PG.Game.Tests;

/// <summary>18.12: обход по кругу, как волки вокруг добычи (CircleMotion) и круг из кода (Circle).</summary>
public class CircleTests
{
    [Fact]
    public void Point_and_angle_agree()
    {
        var center = new Vector3(2, 1, -3);
        foreach (float degrees in new[] { 0f, 45, 90, 200, 359 })
        {
            var point = Circle.Point(center, 5, degrees);
            Assert.Equal(5, Vector3.Distance(center, point), 3);
            Assert.Equal(degrees, Circle.Angle(center, point), 2);
            Assert.Equal(center.Y, point.Y);
        }
        Assert.Equal(new Vector3(0, 0, -1), Circle.Point(Vector3.Zero, 1, 90), new Vector3Comparer());     // 90° — «вперёд» (−Z)
    }

    [Fact]
    public void Walks_round_at_its_radius_and_faces_the_way()
    {
        var place = new Transform { Position = Vector3.Zero, Rotation = Quaternion.Identity, Scale = Vector3.One };
        var circle = new CircleMotion { Radius = 4, Speed = 2, FaceForward = true };
        CircleMotionSystem.Step(ref place, ref circle, .01f);              // без цели: встал на круг вокруг места запуска
        var before = place.Position;
        for (int frame = 0; frame < 100; frame++) CircleMotionSystem.Step(ref place, ref circle, .01f);
        Assert.Equal(4, place.Position.Length(), 2);                         // всё время на круге
        float walked = Circle.DegreesFor(2 * 1f, 4);                         // за секунду — 2 метра по кругу
        Assert.Equal(Circle.Angle(Vector3.Zero, before) + walked, Circle.Angle(Vector3.Zero, place.Position), 1);
        var ahead = Circle.Direction(circle.Angle, false);
        Assert.True(Vector3.Dot(place.Forward, ahead) > .99f);              // смотрит по ходу
    }

    [Fact]
    public void Wolf_circles_a_running_prey_without_jumping()
    {
        var code = new GameCode();
        Characters.AddTo(code);
        using var world = World.Current = new World(code);
        Put(world, "prey", """{"Transform":{"Position":[0,0,0]}}""");
        Put(world, "wolf", """{"Transform":{"Position":[6,0,0]},"CircleMotion":{"Center":"prey","Radius":4,"Speed":3}}""");
        Vector3 Wolf() => world.Find("wolf")!.Value.GetComponent<Transform>().Position;
        float most = 3 * 2 / 60f + 1e-4f;                                     // скорость × догон за кадр
        for (int frame = 0; frame < 180; frame++)
        {
            var was = Wolf();
            world.Step(1 / 60f);
            Assert.True(Vector3.Distance(was, Wolf()) <= most, $"кадр {frame}: прыжок {Vector3.Distance(was, Wolf())}");
        }
        Assert.Equal(4, Wolf().Length(), 1);                                  // вышел на круг вокруг добычи
        ref var prey = ref world.Find("prey")!.Value.GetComponent<Transform>();
        prey.Position = new Vector3(10, 0, 0);                                // добыча отбежала
        for (int frame = 0; frame < 600; frame++)
        {
            var was = Wolf();
            world.Step(1 / 60f);
            Assert.True(Vector3.Distance(was, Wolf()) <= most);               // не прыгает за ней, а бежит
        }
        Assert.Equal(4, Vector3.Distance(new Vector3(10, 0, 0), Wolf()), 1);  // и снова кружит вокруг
    }

    [Fact]
    public void One_line_in_code_starts_and_stops_circling()
    {
        var code = new GameCode();
        Characters.AddTo(code);
        using var world = World.Current = new World(code);
        Put(world, "hero", """{"Transform":{"Position":[0,0,0]}}""");
        Put(world, "wolf", """{"Transform":{"Position":[4,0,0]}}""");
        var wolf = new ObjectLink(world.Find("wolf")!.Value);
        wolf.CircleAround(new ObjectLink(world.Find("hero")!.Value), 4, 3);
        world.Step(1 / 60f);                                                 // компонент добавляется в конце кадра
        var start = wolf.Position;
        for (int frame = 0; frame < 60; frame++) world.Step(1 / 60f);
        Assert.NotEqual(start, wolf.Position);                               // пошёл по кругу
        Assert.Equal(4, wolf.Position.Length(), 1);
        wolf.StopCircling();
        world.Step(1 / 60f);
        var stopped = wolf.Position;
        for (int frame = 0; frame < 30; frame++) world.Step(1 / 60f);
        Assert.Equal(stopped, wolf.Position);                                // стоит
    }

    [Fact]
    public void RotateAround_like_Unity()
    {
        var place = new Transform { Position = new Vector3(5, 0, 0), Rotation = Quaternion.Identity, Scale = Vector3.One };
        place.RotateAround(Vector3.Zero, Vector3.up, 90);                      // по часовой сверху: справа → к зрителю (+Z)
        Assert.Equal(new Vector3(0, 0, 5), place.Position, new Vector3Comparer());
        Assert.Equal(new Vector3(0, 0, 5), Vector3.RotateAround(new Vector3(5, 0, 0), Vector3.zero, Vector3.up, 90), new Vector3Comparer());
        for (int frame = 0; frame < 100; frame++) place.RotateAround(new Vector3(1, 0, 1), Vector3.up, 7);
        Assert.Equal(Vector3.Distance(new Vector3(1, 0, 1), new Vector3(0, 0, 5)), Vector3.Distance(new Vector3(1, 0, 1), place.Position), 3);
    }

    [Fact]
    public void Pack_spreads_round_the_prey_and_widens_the_circle()
    {
        var code = new GameCode();
        Characters.AddTo(code);
        using var world = World.Current = new World(code);
        Put(world, "prey", """{"Transform":{"Position":[0,0,0]}}""");
        foreach (var (id, x, z) in new[] { ("a", 3.0, 0.1), ("b", 3.0, -0.1), ("c", 3.0, 0.2) })        // трое сбились в кучу
            Put(world, id, $"{{\"Transform\":{{\"Position\":[{x.ToString(System.Globalization.CultureInfo.InvariantCulture)},0,{z.ToString(System.Globalization.CultureInfo.InvariantCulture)}]}},\"CircleMotion\":{{\"Center\":\"prey\",\"Radius\":0.5,\"Speed\":2,\"Gap\":3}}}}");
        for (int frame = 0; frame < 900; frame++) world.Step(1 / 60f);
        var angles = new[] { "a", "b", "c" }.Select(id => world.Find(id)!.Value.GetComponent<CircleMotion>().Angle).OrderBy(a => a).ToArray();
        Assert.Equal(120, angles[1] - angles[0], 0);                         // разошлись через равные промежутки
        Assert.Equal(120, angles[2] - angles[1], 0);
        float fits = 3 * 3 / (2 * MathF.PI);                                  // трое с промежутком 3 м: круг шире Radius 0.5
        Assert.Equal(fits, world.Find("a")!.Value.GetComponent<Transform>().Position.Length(), 1);
    }

    [Fact]
    public void Nav_agent_is_sent_along_the_circle_not_moved()
    {
        var code = new GameCode();
        Characters.AddTo(code);
        NavComponents.AddTo(code);
        using var world = World.Current = new World(code);
        Put(world, "prey", """{"Transform":{"Position":[0,0,0]}}""");
        Put(world, "wolf", """{"Transform":{"Position":[4,0,0]},"NavAgent":{},"CircleMotion":{"Center":"prey","Radius":4,"Speed":2}}""");
        world.Step(1 / 60f);
        var wolf = world.Find("wolf")!.Value;
        var agent = wolf.GetComponent<NavAgent>();
        Assert.Equal(4, agent.Destination.Length(), 1);                       // идти к точке на круге
        Assert.NotEqual(new Vector3(4, 0, 0), agent.Destination);             // чуть впереди по кругу
    }

    private static void Put(World world, string id, string components) =>
        world.Put(id, PG.Core.EntityRecord.Parse(System.Text.Json.JsonDocument.Parse("{\"components\":" + components + "}").RootElement));

    private sealed class Vector3Comparer : IEqualityComparer<Vector3>
    {
        public bool Equals(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < 1e-4f;
        public int GetHashCode(Vector3 v) => 0;
    }
}
