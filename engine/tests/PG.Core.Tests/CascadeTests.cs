using System.Numerics;
using PG.Core.Baking;
using Xunit;

namespace PG.Core.Tests;

public sealed class CascadeTests
{
    [Fact]
    public void SmallRoomIsCountedWhole()
    {
        var one = Assert.Single(Cascades.Plan(Vector3.Zero, new(20, 6, 20), 1, new(5, 1, 5)));
        Assert.Equal((22, 8, 22, 0), (one.X, one.Y, one.Z, one.FirstX));
    }

    [Theory, InlineData(0, 0, 0), InlineData(-25, 3, -9), InlineData(900, -900, 0)]
    public void HugeBoxFollowsTheCamera(float x, float y, float z)
    {
        Vector3 low = new(-250, -122, -250), size = new(500, 250, 500), eye = new(x, y, z);
        var plan = Cascades.Plan(low, size, 1, eye);
        Assert.Equal(Cascades.Levels, plan.Length);
        Assert.True(plan.Sum(c => c.Count) <= 120_000);
        for (int i = 0; i < plan.Length; i++)
        {
            Assert.Equal(MathF.Pow(3, i) / 2, plan[i].Step, .001f);
            Assert.True(plan[i].FirstX >= 0 && plan[i].FirstY >= 0 && plan[i].FirstZ >= 0);
            var inside = Vector3.Clamp(eye, low, low + size) - plan[i].Start;           // камера внутри слоя и не у самого края
            Assert.True(inside.X >= 0 && inside.Z >= 0 && inside.X <= plan[i].Size.X + plan[i].Step && inside.Z <= plan[i].Size.Z + plan[i].Step);
        }
    }

    [Fact]
    public void SmallStepOfTheCameraMovesNothing()
    {
        Vector3 low = new(-250), size = new(500);
        var a = Cascades.Plan(low, size, 1, new(.1f, .1f, .1f));
        Assert.Equal(a, Cascades.Plan(low, size, 1, new(.9f, .5f, .9f)));
        var far = Cascades.Plan(low, size, 1, new(60, 0, 0));
        Assert.True(a[0].SameLattice(far[0]) && a[0] != far[0]);
    }

    private static ColorCells Box(uint wall, uint glow)
    {
        const int N = 20;
        var (cells, glows) = (new uint[N * N * N], new uint[N * N * N]);
        for (int i = 0; i < cells.Length; i++)
            if (i % N is 0 or N - 1 || i / N % N is 0 or N - 1 || i / N / N is 0 or N - 1) (cells[i], glows[i]) = (wall, glow);
        return new ColorCells(new Vector3(-5), N, N, N, .5f, cells, glows);
    }

    [Fact]
    public void LightAroundTheEye()
    {
        static Vector3 Sky(Vector3 way) => Vector3.One;
        Assert.Equal(Vector3.One, EyeLight.Around([Box(0, 0)], Vector3.Zero, Sky));
        Assert.Equal(Vector3.Zero, EyeLight.Around([Box(0xff808080, 0)], Vector3.Zero, Sky));
        var red = EyeLight.Around([Box(0xff808080, ColorCells.Pack(new(.5f, 0, 0)))], Vector3.Zero, Sky);
        Assert.True(red.X > .4f && red.Y == 0, red.ToString());
    }
}
