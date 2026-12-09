using System.Numerics;
using PG.Core.Terrains;
using Xunit;

namespace PG.Core.Tests;

/// <summary>Рассыпка по правилам: места из правил, одинаковые при каждом расчёте.</summary>
public class ScatterRuleTests
{
    private static ScatterRule Rule(int layer = 0, float maxSlope = 30, float density = 4, float spacing = 1) =>
        new(new Vector2(40, 40), density, spacing, 7, layer, .5f, -1000, 1000, 0, maxSlope, .8f, 1.2f, true);

    /// <summary>Левая половина ровная и травяная (слой 1), правая — крутая и каменная (слой 3).</summary>
    private static LandSample? Land(float x, float z) => x < 0 ? new LandSample(0, 2, [1, 0, 0, 0, 0, 0, 0, 0]) : new LandSample(x, 45, [0, 0, 1, 0, 0, 0, 0, 0]);

    [Fact]
    public void SameRuleSamePlaces() => Assert.Equal(Rule().Generate(Vector2.Zero, Land), Rule().Generate(Vector2.Zero, Land));

    [Fact]
    public void StaysOffSteepGround()
    {
        var all = Rule().Generate(Vector2.Zero, Land);
        Assert.NotEmpty(all);
        Assert.All(all, p => Assert.True(p.X < 0));
    }

    [Fact]
    public void FollowsTheLayer()
    {
        var rocks = Rule(layer: 3, maxSlope: 90).Generate(Vector2.Zero, Land);
        Assert.NotEmpty(rocks);
        Assert.All(rocks, p => Assert.True(p.X >= 0));
    }

    [Fact]
    public void DensityAndSpacingHold()
    {
        var all = Rule(maxSlope: 90, density: 10, spacing: 1.5f).Generate(Vector2.Zero, Land);
        Assert.InRange(all.Count, 40 * 40 * 10 / 100 * .6, 40 * 40 * 10 / 100 * 1.2);       // 10 на 100 м²
        for (int i = 0; i < all.Count; i++)
            for (int j = i + 1; j < all.Count; j++)
                Assert.True(Vector2.Distance(new(all[i].X, all[i].Z), new(all[j].X, all[j].Z)) >= 1.5f - 1e-3f);
        Assert.All(all, p => Assert.InRange(p.Scale, .8f, 1.2f));
    }

    [Fact]
    public void NoLandNothingGrows() => Assert.Empty(Rule().Generate(Vector2.Zero, (_, _) => null));
}
