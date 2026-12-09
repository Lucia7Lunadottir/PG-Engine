using System.Numerics;
using PG.Core.Terrains;
using Xunit;

namespace PG.Core.Tests;

public class LandTests
{
    private const int Side = 129;
    private const float Size = 128;

    private static float At(float[] h, float x, float z) => LandBrush.Height(h, Side, Size, new(x, z))!.Value;

    [Fact]
    public void RaisesAroundThePointAndSaysWhere()
    {
        var h = new float[Side * Side];
        var area = LandBrush.Raise(h, Side, Size, new(10, -20), 4, -2);
        Assert.Equal(-2, At(h, 10, -20), .001f);
        Assert.InRange(At(h, 12, -20), -1.5f, -.5f);
        Assert.Equal(0, At(h, 15, -20));
        Assert.Equal(0, At(h, -20, 10));
        Assert.Equal(new LandArea(70, 40, 78, 48), area);
    }

    [Theory]
    [InlineData(64, 64)]
    [InlineData(-64, 64)]
    [InlineData(500, 0)]
    [InlineData(float.NaN, 0)]
    public void EdgesAndNonsenseAreSafe(float x, float z)
    {
        var h = new float[Side * Side];
        var area = LandBrush.Raise(h, Side, Size, new(x, z), 5, 1);
        Assert.True(area.Empty || area is { X0: >= 0, Z0: >= 0, X1: < Side, Z1: < Side });
        Assert.True(LandBrush.Raise(h, Side, Size, default, 0, 1).Empty && LandBrush.Raise(h, Side, Size, default, float.NaN, 1).Empty);
        Assert.Null(LandBrush.Height(h, Side, Size, new(65, 0)));
        Assert.Null(LandBrush.Height(h, Side, Size, new(float.NaN, 0)));
    }

    [Fact]
    public void FlattensSmoothsAndPaints()
    {
        var h = new float[Side * Side];
        LandBrush.Flatten(h, Side, Size, default, 6, 3, 1);
        Assert.Equal(3, At(h, 0, 0), .001f);
        float before = At(h, 0, 0) - At(h, 4, 0);
        for (int i = 0; i < 50; i++) LandBrush.Smooth(h, Side, Size, default, 8, 1);
        Assert.True(At(h, 0, 0) - At(h, 4, 0) < before);
        var paint = new byte[Side * Side * TerrainData.Layers];             // восемь долей на точку
        for (int i = 0; i < paint.Length; i += TerrainData.Layers) paint[i] = 255;
        LandBrush.Paint(paint, Side, Size, default, 5, 3, 1);
        int middle = (Side / 2 * Side + Side / 2) * TerrainData.Layers;
        Assert.Equal([0, 0, 0, 255, 0, 0, 0, 0], paint[middle..(middle + 8)]);
        Assert.Equal([255, 0, 0, 0, 0, 0, 0, 0], paint[..8]);
        LandBrush.Paint(paint, Side, Size, default, 5, 5, 1);                // шестой слой
        Assert.Equal([0, 0, 0, 0, 0, 255, 0, 0], paint[middle..(middle + 8)]);
    }

    [Fact]
    public void TreesSurviveTheFileAndRemovalIsRound()
    {
        var all = new List<TreePlace> { new(1, 2, 3, 4), new(5, 5, 0, 1), new(5.9f, 5, 0, 1) };
        Assert.Equal(all, TreeData.Read(TreeData.Write(all)));
        Assert.Equal(1, TreeData.RemoveNear(all, new(6.5f, 5), 1));
        Assert.Equal(2, all.Count);
        foreach (var bad in new[] { "", "!!", "AAAA", Convert.ToBase64String(new byte[50]) }) Assert.Empty(TreeData.Read(bad));
    }

    private static byte Mark(TrackMap map, float x, float z) =>
        map.Cells[((int)MathF.Floor(z / TrackMap.Cell) & (TrackMap.Side - 1)) * TrackMap.Side + ((int)MathF.Floor(x / TrackMap.Cell) & (TrackMap.Side - 1))];

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-300, 777)]
    public void TrackStaysWhileCameraIsNear(float x, float z)
    {
        var map = new TrackMap();
        map.Stamp(x, z, .2f, 1);            // камеры ещё не было
        Assert.All(map.Cells, c => Assert.Equal(0, c));
        map.Step(x, z, 0, 0);
        map.Stamp(x + 3, z, .2f, 1);
        Assert.Equal(255, Mark(map, x + 3, z));
        Assert.Equal(0, Mark(map, x + 4, z));
        for (int i = 0; i < 20; i++) map.Step(x - i, z, .1f, 0);
        Assert.Equal(255, Mark(map, x + 3, z));
        for (int i = 20; i < 40; i++) map.Step(x - i, z, .1f, 0);       // ушли далеко: там уже другое место
        Assert.All(map.Cells, c => Assert.Equal(0, c));
        map.Step(x + 5000, z, .1f, 0);
        map.Stamp(x, z, .2f, 1);
        Assert.All(map.Cells, c => Assert.Equal(0, c));
    }

    [Fact]
    public void TrackFades()
    {
        var map = new TrackMap();
        map.Step(0, 0, 0, 10);
        map.Stamp(0, 0, .3f, 1);
        for (int i = 0; i < 300; i++) map.Step(0, 0, 1 / 60f, 10);
        Assert.InRange(Mark(map, 0, 0), 100, 160);
        for (int i = 0; i < 400; i++) map.Step(0, 0, 1 / 60f, 10);
        Assert.Equal(0, Mark(map, 0, 0));
    }
}
