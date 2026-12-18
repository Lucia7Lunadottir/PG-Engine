using System.Numerics;
using PG.Navigation.Flat;
using Xunit;

namespace PG.Navigation.Tests;

public class FlatNavigationTests
{
    private const float Cell = .25f;

    private static FlatBox Box(float left, float bottom, float right, float top) =>
        new(new Vector3((left + right) / 2, (bottom + top) / 2, 0), Quaternion.Identity, new Vector3((right - left) / 2, (top - bottom) / 2, 1), 0);

    private static FlatGrid Grid(params FlatShape[] shapes) => FlatGrid.Build(shapes, new Vector2(-12, -6), new Vector2(12, 12), Cell);

    // --- вид сверху ------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TopDownGoesAroundAWall(bool wall)
    {
        var planner = new TopDownPlanner(Grid(wall ? [Box(-.5f, -4, .5f, 4)] : [Box(20, 20, 21, 21)]));
        var way = new List<Vector2>();
        Assert.True(planner.Path(new Vector2(-4, 0), new Vector2(4, 0), .4f, way));
        Assert.Equal(new Vector2(4, 0), way[^1]);
        float length = Length(new Vector2(-4, 0), way);
        if (wall)
        {
            Assert.True(length > 9.5f, $"{length}");                              // в обход стены высотой 8 м
            Assert.Contains(way, point => MathF.Abs(point.Y) > 4);
        }
        else
            Assert.Single(way);                                                  // прямо, без поворотов
        for (int index = 0; index < way.Count; index++)
            Assert.True(planner.Visible(index == 0 ? new Vector2(-4, 0) : way[index - 1], way[index], .4f));
    }

    [Theory]
    [InlineData(.3f, true)]
    [InlineData(.7f, false)]
    public void TopDownSqueezesOnlyThroughAWideEnoughGap(float radius, bool fits)
    {
        // стена поперёк всего мира с проходом 1 м
        var planner = new TopDownPlanner(Grid(Box(-.5f, -6, .5f, -.5f), Box(-.5f, .5f, .5f, 12)));
        var way = new List<Vector2>();
        Assert.Equal(fits, planner.Path(new Vector2(-4, 0), new Vector2(4, 0), radius, way));
        if (!fits) Assert.True(way.Count == 0 || way[^1].X < 0);               // дошёл как можно ближе, но со своей стороны
    }

    [Fact]
    public void TopDownNearestLeavesTheWall()
    {
        var planner = new TopDownPlanner(Grid(Box(-1, -1, 1, 1)));
        var place = planner.Nearest(Vector2.Zero, .3f, 3)!.Value;
        Assert.True(MathF.Max(MathF.Abs(place.X), MathF.Abs(place.Y)) > 1.2f, $"{place}");
        Assert.Null(planner.Nearest(Vector2.Zero, .3f, .5f));
    }

    // --- вид сбоку -------------------------------------------------------------------------------------------------

    private static readonly Jumper Hero = new(.8f, 1.2f, 2.5f, 6, 9.81f);

    private static List<FlatStep> Side(FlatGrid grid, Vector2 from, Vector2 to, out bool whole, Jumper? who = null)
    {
        var graph = SideViewGraph.Build(grid, who ?? Hero);
        var steps = new List<FlatStep>();
        whole = graph.Path(from, to, steps);
        return steps;
    }

    [Fact]
    public void SideWalksAlongTheFloor()
    {
        var steps = Side(Grid(Box(-10, -1, 10, 0)), new Vector2(-5, 0), new Vector2(5, 0), out bool whole);
        Assert.True(whole);
        Assert.All(steps, step => Assert.Equal(StepKind.Walk, step.Kind));
        Assert.Single(steps);                                                   // прямо: один шаг до конца
        Assert.Equal(5, steps[^1].Point.X, .2f);
    }

    [Theory]
    [InlineData(1.5f, true)]
    [InlineData(4f, false)]
    public void SideJumpsOntoALedgeOnlyIfHighEnough(float ledge, bool reachable)
    {
        // пол и уступ справа; обойти нельзя: уступ до потолка мира... ниже него — стена
        var grid = Grid(Box(-10, -1, 10, 0), Box(2, 0, 10, ledge));
        var steps = Side(grid, new Vector2(-5, 0), new Vector2(6, ledge), out bool whole);
        Assert.Equal(reachable, whole);
        Assert.Equal(reachable, steps.Exists(step => step.Kind == StepKind.Jump));
        if (reachable) Assert.Equal(ledge, steps[^1].Point.Y, .2f);
    }

    [Theory]
    [InlineData(2f, true)]
    [InlineData(9f, false)]
    public void SideJumpsOverAGapOnlyIfNarrowEnough(float gap, bool reachable)
    {
        var grid = Grid(Box(-12, -1, 0, 0), Box(gap, -1, 12, 0));
        var steps = Side(grid, new Vector2(-4, 0), new Vector2(gap + 3, 0), out bool whole);
        Assert.Equal(reachable, whole);
        if (reachable)
        {
            var jump = steps.Find(step => step.Kind == StepKind.Jump);
            Assert.True(jump.Point.X >= gap - Hero.Width / 2, $"{jump}");          // тело уже хоть краем над той площадкой
        }
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(2.5f)]
    public void SideGetsOffALedgeButCannotClimbBack(float jump)
    {
        // высокий уступ 5 м слева: вниз — падением (или прыжком вниз, если прыгать умеет), обратно — никак
        var grid = Grid(Box(-12, -1, 12, 0), Box(-12, 0, -2, 5));
        var who = Hero with { JumpHeight = jump };
        var down = Side(grid, new Vector2(-6, 5), new Vector2(4, 0), out bool downWhole, who);
        Assert.True(downWhole);
        Assert.Contains(down, step => step.Kind == (jump > 0 ? StepKind.Jump : StepKind.Fall) || step.Kind == StepKind.Fall);
        if (jump == 0) Assert.DoesNotContain(down, step => step.Kind == StepKind.Jump);
        Side(grid, new Vector2(4, 0), new Vector2(-6, 5), out bool upWhole, who);
        Assert.False(upWhole);
    }

    [Fact]
    public void SideDoesNotJumpThroughACeiling()
    {
        // над уступом в 2 м — потолок над самым краем: дуга в него упирается, а пешком обхода нет
        var grid = Grid(Box(-12, -1, 12, 0), Box(2, 0, 12, 2), Box(-3, 2.6f, 12, 3));
        Side(grid, new Vector2(-6, 0), new Vector2(6, 2), out bool whole);
        Assert.False(whole);
        var open = Grid(Box(-12, -1, 12, 0), Box(2, 0, 12, 2), Box(20, 20, 21, 21));
        Side(open, new Vector2(-6, 0), new Vector2(6, 2), out bool openWhole);
        Assert.True(openWhole);
    }

    private static float Length(Vector2 start, List<Vector2> way)
    {
        float length = 0;
        foreach (var point in way) (length, start) = (length + Vector2.Distance(start, point), point);
        return length;
    }
}
