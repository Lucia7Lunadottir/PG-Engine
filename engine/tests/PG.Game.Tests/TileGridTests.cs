using PG.Core.Tiles;
using Xunit;

namespace PG.Tests;

/// <summary>TileGrid: строка клеток туда и обратно, ряды для физики, кривые записи не роняют чтение.</summary>
public sealed class TileGridTests
{
    [Fact]
    public void WritesWhatItReadsInOrder()
    {
        var grid = TileGrid.Read("2,1,5;0,0,3;1,0,3;");
        Assert.Equal("0,0,3;1,0,3;2,1,5;", grid.Write());
        Assert.True(grid.Set(-1, 0, 7));
        Assert.False(grid.Set(-1, 0, 7));
        Assert.True(grid.Clear(2, 1));
        Assert.Equal("-1,0,7;0,0,3;1,0,3;", grid.Write());
    }

    [Fact]
    public void RunsJoinNeighboursInARow()
    {
        var grid = TileGrid.Read("0,0,1;1,0,1;2,0,1;5,0,1;0,1,1;");
        Assert.Equal([(0, 2, 0), (5, 5, 0), (0, 0, 1)], grid.Runs().OrderBy(r => r.Y).ThenBy(r => r.From));
    }

    [Theory]
    [InlineData("")]
    [InlineData("garbage;1,2;3,4,-1;a,b,c")]
    public void BadTextGivesNoCells(string text) => Assert.Equal(0, TileGrid.Read(text).Count);
}
