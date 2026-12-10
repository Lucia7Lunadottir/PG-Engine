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

    /// <summary>
    /// Её лес в 5 км² (10.12): больше предела — не полосой у края (раньше 100 000 кончались на первых рядах, в середине
    /// было поле), а реже по всей площади.
    /// </summary>
    [Fact]
    public void HugeForestIsThinnedEverywhereNotCutInAStrip()
    {
        var rule = new ScatterRule(new Vector2(4000, 4000), 10, 1, 7, 0, .5f, -1000, 1000, 0, 90, .8f, 1.2f, true);      // хотелось бы 1,6 млн
        var all = rule.Generate(Vector2.Zero, (_, _) => new LandSample(0, 0, [1, 0, 0, 0, 0, 0, 0, 0]));
        Assert.InRange(all.Count, ScatterRule.Most * 9 / 10, ScatterRule.Most);
        Assert.True(all.Max(p => p.Z) > 1900 && all.Min(p => p.Z) < -1900, "лес до обоих краёв");
        Assert.InRange(all.Count(p => p.Z > 0) / (float)all.Count, .45f, .55f);
    }
}
