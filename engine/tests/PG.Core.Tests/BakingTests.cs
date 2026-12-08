using System.Numerics;
using PG.Core.Baking;
using Xunit;

namespace PG.Core.Tests;

public sealed class BakingTests
{
    private static void Wall(List<Vector3> points, Vector3 a, Vector3 b, Vector3 c, Vector3 d) => points.AddRange([a, b, c, a, c, d]);

    /// <summary>Пол 20 на 20, смотрит вверх.</summary>
    private static List<Vector3> Floor()
    {
        var p = new List<Vector3>();
        Wall(p, new(-10, 0, 10), new(10, 0, 10), new(10, 0, -10), new(-10, 0, -10));
        return p;
    }

    private static Probe At(List<Vector3> points, Vector3 color, Vector3 place, Func<Vector3, Vector3> sky, params BakeLamp[] lamps) =>
        new LightBaker(new BakeScene(points.ToArray(), Enumerable.Repeat(color, points.Count / 3).ToArray(), lamps, sky)).Bake(new ProbeGrid(place, 1, 1, 1, 1), 4096, 3)[0];

    [Fact]
    public void TreeFindsTheSameAsBruteForce()
    {
        var random = new Random(3);
        Vector3 Any(float s) => new Vector3(random.NextSingle() - .5f, random.NextSingle() - .5f, random.NextSingle() - .5f) * s;
        var points = new Vector3[900];
        for (int i = 0; i < points.Length; i += 3)
        {
            var at = Any(20);
            for (int k = 0; k < 3; k++) points[i + k] = at + Any(4);
        }
        var whole = new RayTree(points);
        var single = Enumerable.Range(0, 300).Select(i => new RayTree(points[(i * 3)..(i * 3 + 3)])).ToArray();
        int found = 0;
        for (int i = 0; i < 500; i++)
        {
            Vector3 from = Any(40), way = Vector3.Normalize(Any(1));
            float best = single.Min(t => t.Cast(from, way, 1000).Distance);
            Assert.Equal(best, whole.Cast(from, way, 1000).Distance, 3);
            Assert.Equal(best < 1000, whole.Blocked(from, way, 1000));
            if (best < 1000) found++;
        }
        Assert.InRange(found, 50, 450);
    }

    [Fact]
    public void EmptySceneGivesTheSky()
    {
        var probe = At([], Vector3.One, Vector3.Zero, _ => new Vector3(.5f));
        foreach (var n in (Vector3[])[Vector3.UnitY, -Vector3.UnitY, Vector3.UnitX]) Assert.Equal(.5f, probe.Light(n).X, 1);
        var top = At([], Vector3.One, Vector3.Zero, way => way.Y > 0 ? Vector3.One : Vector3.Zero);
        Assert.True(top.Light(Vector3.UnitY).X > .85f && top.Light(-Vector3.UnitY).X < .15f);
    }

    [Fact]
    public void RedFloorPaintsLightRed()
    {
        var sun = new BakeLamp(default, -Vector3.UnitY, Vector3.One, 0, -1, -1);
        var down = At(Floor(), new(1, 0, 0), new(0, 1, 0), _ => Vector3.Zero, sun).Light(-Vector3.UnitY);
        Assert.True(down.X > .5f && down.Y < .01f, down.ToString());
        var none = At(Floor(), new(1, 0, 0), new(0, 1, 0), _ => Vector3.Zero).Light(-Vector3.UnitY);
        Assert.Equal(0, none.X, 3);
    }

    [Fact]
    public void RoofHidesTheSkyAndTheSun()
    {
        var points = Floor();
        Wall(points, new(-10, 3, -10), new(10, 3, -10), new(10, 3, 10), new(-10, 3, 10));
        var sun = new BakeLamp(default, -Vector3.UnitY, Vector3.One, 0, -1, -1);
        var dark = At(points, Vector3.One * .8f, new(0, 1.5f, 0), _ => Vector3.One, sun).Light(Vector3.UnitY).X;
        var open = At(Floor(), Vector3.One * .8f, new(0, 1.5f, 0), _ => Vector3.One, sun).Light(Vector3.UnitY).X;
        Assert.True(dark < open * .5f, $"{dark} {open}");
    }

    [Fact]
    public void LampShinesOnlyWithinItsRange()
    {
        float Under(float range) => At(Floor(), Vector3.One, new(0, 1, 0), _ => Vector3.Zero, new BakeLamp(new(0, 4, 0), default, Vector3.One * 20, range, -1, -1)).Light(-Vector3.UnitY).X;
        Assert.True(Under(10) > .1f && Under(3) < .001f);
    }

    [Fact]
    public void PointInsideAWallBorrowsFromNeighbours()
    {
        var points = new List<Vector3>();
        Vector3 C(int x, int y, int z) => new Vector3(x, y, z) * .4f;
        Wall(points, C(-1, 1, 1), C(1, 1, 1), C(1, 1, -1), C(-1, 1, -1));
        Wall(points, C(-1, -1, -1), C(1, -1, -1), C(1, -1, 1), C(-1, -1, 1));
        Wall(points, C(1, -1, 1), C(1, -1, -1), C(1, 1, -1), C(1, 1, 1));
        Wall(points, C(-1, -1, -1), C(-1, -1, 1), C(-1, 1, 1), C(-1, 1, -1));
        Wall(points, C(-1, -1, 1), C(1, -1, 1), C(1, 1, 1), C(-1, 1, 1));
        Wall(points, C(1, -1, -1), C(-1, -1, -1), C(-1, 1, -1), C(1, 1, -1));
        var scene = new BakeScene(points.ToArray(), Enumerable.Repeat(Vector3.One * .5f, 12).ToArray(), [], _ => Vector3.One);
        var all = new LightBaker(scene).Bake(new ProbeGrid(new(-1, 0, 0), 3, 1, 1, 1), 512, 2);
        Assert.True(all[1].Light(Vector3.UnitY).X > .3f, all[1].ToString());
    }

    [Fact]
    public void GlowingFloorLightsWhatIsAboveIt()
    {
        var floor = Floor();
        var scene = new BakeScene(floor.ToArray(), [Vector3.Zero, Vector3.Zero], [], _ => Vector3.Zero, [new(3, 0, 0), new(3, 0, 0)]);       // чёрный, но светится
        var light = new LightBaker(scene).Bake(new ProbeGrid(new(0, 1, 0), 1, 1, 1, 1), 2048, 1)[0].Light(-Vector3.UnitY);
        Assert.True(light.X > 2 && light.Y == 0, light.ToString());
        var cells = ColorCells.Make(scene, new(-10, -1, -10), new(20, 4, 20), .5f);
        Assert.All(Enumerable.Range(0, cells.Cells.Length), i => Assert.Equal(cells.Cells[i] != 0, cells.Glows[i] != 0));
        Assert.All(ColorCells.Make(scene with { Glows = null }, new(-10, -1, -10), new(20, 4, 20), .5f).Glows, g => Assert.Equal(0u, g));
    }

    [Theory, InlineData(.01f, .5f, 0f), InlineData(1f, 1f, 1f), InlineData(100f, 3f, 40f), InlineData(0f, 0f, 0f)]
    public void GlowSurvivesPacking(float x, float y, float z)
    {
        uint p = ColorCells.Pack(new(x, y, z));
        var back = new Vector3(p & 255, p >> 8 & 255, p >> 16 & 255) / 255 * MathF.Pow(2, (p >> 24) - 128f);
        float most = Math.Max(x, Math.Max(y, z));
        if (most == 0) Assert.Equal(0u, p);
        else Assert.True((back - new Vector3(x, y, z)).Length() < most * .01f, back.ToString());
    }
}
