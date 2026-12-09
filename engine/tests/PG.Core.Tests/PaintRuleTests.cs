using System.Text.Json;
using PG.Core;
using PG.Core.Terrains;
using Xunit;

namespace PG.Core.Tests;

/// <summary>Раскраска земли по высоте и склону: правила поверх ручной краски.</summary>
public class PaintRuleTests
{
    private const int Side = 33;
    private const float Size = 32;          // метр на клетку

    /// <summary>Слева ровно на высоте 0, справа крутая стена вверх (45°), дальше плато на 20 м.</summary>
    private static float[] Hill()
    {
        var h = new float[Side * Side];
        for (int z = 0; z < Side; z++)
            for (int x = 0; x < Side; x++)
                h[z * Side + x] = x < 10 ? 0 : x < 30 ? x - 10 : 20;
        return h;
    }

    private static byte[] Grass() => TerrainData.Join(TerrainData.Paint("", Side), TerrainData.Paint("", Side, first: false));       // всё — первый слой

    private static int LayerAt(byte[] paint, int x, int z)
    {
        int at = (z * Side + x) * TerrainData.Layers, best = 0;
        for (int n = 1; n < TerrainData.Layers; n++)
            if (paint[at + n] > paint[at + best]) best = n;
        return best + 1;
    }

    private static IReadOnlyList<PaintRule> Rules(string json) => PaintRule.Read(JsonDocument.Parse(json).RootElement);

    [Fact]
    public void SteepIsRockHighIsSnowFlatStaysPainted()
    {
        var rules = Rules("""[{"Layer": 3, "MinSlope": 30, "Blend": 2}, {"Layer": 4, "MinHeight": 18, "MaxSlope": 10, "Blend": 1}]""");
        var paint = PaintRule.Apply(Grass(), Hill(), Side, Size, rules);
        Assert.Equal(1, LayerAt(paint, 3, 16));          // ровный низ — как покрашено
        Assert.Equal(3, LayerAt(paint, 20, 16));         // склон 45° — камень
        Assert.Equal(4, LayerAt(paint, 32, 16));         // плато наверху — снег
        for (int i = 0; i < Side * Side; i++)
            Assert.Equal(255, Enumerable.Range(0, TerrainData.Layers).Sum(n => paint[i * TerrainData.Layers + n]));
    }

    [Fact]
    public void NoRulesNoChangeAndPaintIsNotTouched()
    {
        var paint = Grass();
        Assert.Same(paint, PaintRule.Apply(paint, Hill(), Side, Size, []));
        var before = (byte[])paint.Clone();
        PaintRule.Apply(paint, Hill(), Side, Size, Rules("""[{"Layer": 2}]"""));
        Assert.Equal(before, paint);
    }

    [Fact]
    public void SlopeIsMeasuredInDegrees() => Assert.Equal(45f, PaintRule.SlopeAt(Hill(), Side, 1, 20, 16), 1);

    [Fact]
    public void NoiseIsSteadyAndInRange()
    {
        for (int i = 0; i < 200; i++)
        {
            float n = Smooth.Noise(i * .37f, i * .91f);
            Assert.InRange(n, 0, 1);
            Assert.Equal(n, Smooth.Noise(i * .37f, i * .91f));
        }
    }
}
