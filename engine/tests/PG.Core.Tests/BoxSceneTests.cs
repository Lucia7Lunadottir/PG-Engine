using System.Numerics;
using PG.Core.Baking;
using Xunit;

namespace PG.Core.Tests;

public class BoxSceneTests
{
    private static ColorCells Volume(int x, int y, int z, params (int X, int Y, int Z)[] full)
    {
        var (cells, glows) = (new uint[x * y * z], new uint[x * y * z]);
        foreach (var (a, b, c) in full)
        {
            cells[a + x * (b + y * c)] = 0xFF000000u | (uint)a;
            glows[a + x * (b + y * c)] = (uint)(b + 1);
        }
        return new ColorCells(Vector3.Zero, x, y, z, 1, cells, glows);
    }

    [Fact]
    public void NumbersOccupiedCubesAcrossVolumes()
    {
        var made = new BoxScene([Volume(5, 4, 4, (4, 0, 0), (1, 3, 2)), Volume(4, 4, 4, (2, 1, 3))]);
        Assert.Equal([(0, 0), (80, 2)], made.Starts);
        Assert.Equal(3, made.Cells.Count(c => c != 0));
        Assert.Equal([1u, 2u, 3u], made.Cells.Where(c => c != 0));
        uint second = made.Cells[80 + 2 + 4 * (1 + 4 * 3)];
        Assert.Equal((0xFF000002u, 2u), (made.Looks[(second - 1) * 2], made.Looks[(second - 1) * 2 + 1]));
    }

    [Fact]
    public void BlockIsFullWhenAnyOfItsCubesIs()
    {
        var made = new BoxScene([Volume(9, 5, 4, (8, 4, 3))]);
        Assert.Equal(6, made.Blocks.Length);
        Assert.Equal([5], Enumerable.Range(0, 6).Where(i => made.Blocks[i] != 0));
        Assert.All(new BoxScene([Volume(9, 5, 4)]).Blocks, b => Assert.Equal(0u, b));
    }
}
