using System.Text.Json;
using PG.Core;
using PG.Core.Terrains;
using Xunit;

namespace PG.Core.Tests;

/// <summary>Сплайны земли: дорога выравнивает, река режет, маска красит. Лепка и краска в файле не меняются.</summary>
public class LandSplineTests
{
    private const int Side = 129;
    private const float Size = 128;         // метр на клетку, середина — точка 64

    private static float H(float[] h, int x, int z) => h[z * Side + x];

    private static int LayerAt(byte[] paint, int x, int z)
    {
        int at = (z * Side + x) * TerrainData.Layers, best = 0;
        for (int n = 1; n < TerrainData.Layers; n++)
            if (paint[at + n] > paint[at + best]) best = n;
        return best + 1;
    }

    private static IReadOnlyList<LandSpline> Read(string json) => LandSpline.Read(JsonDocument.Parse(json).RootElement);

    /// <summary>Холмистая земля: волны по X.</summary>
    private static float[] Hills()
    {
        var h = new float[Side * Side];
        for (int z = 0; z < Side; z++)
            for (int x = 0; x < Side; x++)
                h[z * Side + x] = MathF.Sin(x * .2f) * 3;
        return h;
    }

    [Fact]
    public void RoadIsFlatAlongItsLineAndPainted()
    {
        var h = Hills();
        var paint = TerrainData.Join(TerrainData.Paint("", Side), TerrainData.Paint("", Side, first: false));
        var road = Read("""[{"Mode": "Road", "Width": 6, "Falloff": 4, "Layer": 3, "Points": [[-50, 1, 0], [0, 1, 0], [50, 1, 0]]}]""");
        LandSpline.Shape(h, Side, Size, road);
        LandSpline.Paint(paint, h, Side, Size, road);
        for (int x = 20; x <= 108; x += 4)
        {
            Assert.Equal(1f, H(h, x, 64), 2);                   // на линии — ровно её высота
            Assert.Equal(1f, H(h, x, 66), 2);                   // и в ширину дороги
            Assert.Equal(3, LayerAt(paint, x, 64));
        }
        Assert.Equal(MathF.Sin(40 * .2f) * 3, H(h, 40, 80), 3);  // дальше края — как было
        Assert.Equal(1, LayerAt(paint, 40, 80));
    }

    [Fact]
    public void RiverCutsBelowTheLineButNeverRaises()
    {
        var h = new float[Side * Side];
        Array.Fill(h, 0f);
        var river = Read("""[{"Mode": "River", "Width": 10, "Falloff": 4, "Depth": 3, "Points": [[0, 0, -50], [0, 0, 50]]}]""");
        LandSpline.Shape(h, Side, Size, river);
        Assert.Equal(-3f, H(h, 64, 64), 2);                     // середина русла
        Assert.InRange(H(h, 67, 64), -3f, -.5f);                 // берег мельче
        Assert.Equal(0f, H(h, 90, 64), 3);
        var high = new float[Side * Side];
        Array.Fill(high, -10f);                                  // земля ниже реки: река её не поднимает
        LandSpline.Shape(high, Side, Size, river);
        Assert.Equal(-10f, H(high, 64, 64), 3);
    }

    [Fact]
    public void MaskPaintsInsideAndLeavesShapeAlone()
    {
        var h = Hills();
        var before = (float[])h.Clone();
        var paint = TerrainData.Join(TerrainData.Paint("", Side), TerrainData.Paint("", Side, first: false));
        var mask = Read("""[{"Mode": "Mask", "Closed": true, "Falloff": 1, "Layer": 2, "Points": [[-20, 0, -20], [20, 0, -20], [20, 0, 20], [-20, 0, 20]]}]""");
        LandSpline.Shape(h, Side, Size, mask);
        LandSpline.Paint(paint, h, Side, Size, mask);
        Assert.Equal(before, h);
        Assert.Equal(2, LayerAt(paint, 64, 64));
        Assert.Equal(2, LayerAt(paint, 50, 75));
        Assert.Equal(1, LayerAt(paint, 10, 10));
        for (int i = 0; i < Side * Side; i++)
            Assert.Equal(255, Enumerable.Range(0, TerrainData.Layers).Sum(n => paint[i * TerrainData.Layers + n]));
    }

    [Fact]
    public void FileStaysAsSculpted()
    {
        var json = $$"""{"Size": 128, "Heights": "", "Splines": [{"Mode": "River", "Depth": 2, "Points": [[0, 0, -50], [0, 0, 50]]}]}""";
        var c = new ComponentReader(JsonDocument.Parse(json).RootElement);
        var (heights, _) = LandShape.Read(c);
        Assert.True(heights[64 * Side + 64] < -1.5f);
        Assert.Equal(0f, TerrainData.Heights("", Side)[64 * Side + 64]);
    }
}
