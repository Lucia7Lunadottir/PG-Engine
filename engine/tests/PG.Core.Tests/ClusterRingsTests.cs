using System.Numerics;
using PG.Core.Baking;
using Xunit;

namespace PG.Core.Tests;

/// <summary>
/// Кольца кластеров (её 22.12: «кластеры не делятся на дальних и близких»): вдали кластеры крупнее, таблица меньше,
/// а луч, попавший в землю где угодно — и у границы колец, — находит свой кластер.
/// </summary>
public sealed class ClusterRingsTests
{
    private const float Half = 60;

    private const float Shift = .05f;           // плитки сдвинуты: у границы кольца (10 м) плитка заходит в ближнее кольцо на 5 см

    /// <summary>Открытый мир: земля 120×120 м из метровых плиток по два треугольника, смотрит вверх.</summary>
    private static BakeScene Ground()
    {
        var points = new List<Vector3>();
        for (int row = 0; row < Half * 2; row++)
        {
            for (int column = 0; column < Half * 2; column++)
            {
                float x = column - Half - Shift;
                float z = row - Half - Shift;
                var (a, b, c, d) = (new Vector3(x, 0, z), new Vector3(x + 1, 0, z), new Vector3(x + 1, 0, z + 1), new Vector3(x, 0, z + 1));
                points.AddRange([a, c, b, a, d, c]);
            }
        }
        var colors = Enumerable.Repeat(new Vector3(.5f), points.Count / 3).ToArray();
        return new BakeScene([.. points], colors, [], _ => Vector3.One);
    }

    /// <summary>Номер треугольника земли под точкой.</summary>
    private static int TriangleUnder(Vector3 at)
    {
        float x = at.X + Half + Shift;
        float z = at.Z + Half + Shift;
        int column = (int)MathF.Floor(x);
        int row = (int)MathF.Floor(z);
        bool first = z - row <= x - column;
        return (row * (int)(Half * 2) + column) * 2 + (first ? 0 : 1);
    }

    private static readonly Vector3 Low = new(-Half, -2, -Half), High = new(Half, 2, Half);

    private static ClusterRings Rings() => new(Vector3.Zero, .75f, new Vector3(10), new Vector3(30));

    [Fact]
    public void FarRingsHaveBiggerClustersSoTheTableIsSmaller()
    {
        var scene = Ground();
        var single = ClusterScene.Make(scene, Low, High, .75f);
        var ringed = ClusterScene.Make(scene, Low, High, Rings());
        // земля 120×120 из метровых плиток: при одном размере ≈ 25 600 мелких; с кольцами вдали плитка — уже целый кластер
        Assert.True(ringed.Fine * 3 < single.Fine, $"с кольцами {ringed.Fine}, без колец {single.Fine}");
    }

    [Fact]
    public void EveryHitOnTheGroundFindsItsClusterAlsoAtTheBorderOfRings()
    {
        var ringed = ClusterScene.Make(Ground(), Low, High, Rings());
        int lost = 0;
        float[] across = [0, 47, 9.97f, 9.99f, 29.97f, -10.03f, -30.01f, 10.02f, 30.03f];
        for (float x = -Half + .1f; x < Half - .1f; x += .37f)
        {
            foreach (float z in across)
            {
                var hit = new Vector3(x, 0, z);
                if (ringed.At(hit, TriangleUnder(hit)) < 0) lost++;
            }
        }
        Assert.Equal(0, lost);
    }

    [Fact]
    public void RingOfAPointAndOfABox()
    {
        var rings = Rings();
        Assert.Equal(0, rings.Of(new Vector3(9, 0, -9)));
        Assert.Equal(1, rings.Of(new Vector3(11, 0, 0)));
        Assert.Equal(2, rings.Of(new Vector3(0, 0, 31)));
        Assert.Equal(0, rings.Of(new Vector3(-20, 0, -5), new Vector3(20, 0, 25)));        // треугольник через камеру — дробится мелко
        Assert.Equal(1, rings.Of(new Vector3(12, 0, 0), new Vector3(40, 0, 2)));
        Assert.Equal(2.25f, rings.SizeOf(1));
        Assert.Equal(0, ClusterRings.Single(1).Of(new Vector3(500)));
    }
}
