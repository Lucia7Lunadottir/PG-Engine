using System.Numerics;
using Xunit;

namespace PG.Game.Tests;

public sealed class RandomTests
{
    private static IEnumerable<T> Many<T>(Func<T> make) => Enumerable.Range(0, 5000).Select(_ => make());

    [Fact]
    public void StaysInBounds()
    {
        Assert.All(Many(() => Random.Range(2f, 5f)), v => Assert.InRange(v, 2, 5));
        Assert.Equal([1, 2, 3], Many(() => Random.Range(1, 4)).Distinct().Order());
        Assert.Equal(7, Random.Range(7, 7));
        Assert.All(Many(() => Random.insideUnitCircle), v => Assert.True(v.Length() <= 1.0001f));
        Assert.All(Many(() => Random.insideUnitSphere), v => Assert.True(v.Length() <= 1.0001f));
        Assert.All(Many(() => Random.onUnitSphere), v => Assert.Equal(1, v.Length(), .001f));
        Assert.All(Many(() => Random.rotation), q => Assert.Equal(1, q.Length(), .001f));
        Assert.All(Many(() => Random.Around(new(5, 2, 5), 3)), v => Assert.True(v.Y == 2 && Vector3.Distance(v, new(5, 2, 5)) <= 3.001f));
        Assert.Contains(Random.Pick(["a", "b"]), new[] { "a", "b" });
    }

    /// <summary>Точки ложатся ровно, а не кучей в середине.</summary>
    [Fact]
    public void SpreadsEvenly()
    {
        Assert.InRange(Many(() => Random.insideUnitCircle).Count(v => v.Length() < .5f), 1050, 1450);       // четверть площади
        Assert.InRange(Many(() => Random.insideUnitSphere).Count(v => v.Length() < .5f), 480, 780);         // восьмая объёма
        Assert.InRange(Many(() => Random.Chance(.1f)).Count(v => v), 380, 630);
        var middle = Many(() => Random.onUnitSphere).Aggregate(Vector3.Zero, (a, b) => a + b) / 5000;
        Assert.True(middle.Length() < .06f);
    }

    [Fact]
    public void SeedRepeats()
    {
        Random.InitState(5);
        var first = Many(() => Random.value).Take(10).ToList();
        Random.InitState(5);
        Assert.Equal(first, Many(() => Random.value).Take(10));
    }
}
