using PG.Core.Terrains;
using Xunit;

namespace PG.Core.Tests;

/// <summary>
/// Кисть земли на C#. Перенос с Python (core/land/terrain.py) сверен 16.12 на 18 мазках всеми режимами и формами:
/// высоты и краска совпали точно. Здесь — главное поведение.
/// </summary>
public class TerrainBrushTests
{
    private static LandGrid Flat(float x = 0) => new(new float[129 * 129], new byte[129 * 129 * TerrainData.Layers], 129, 50, x, 0, 0);

    [Fact]
    public void Raise_lifts_under_the_brush_only()
    {
        var land = Flat();
        var w = TerrainBrush.Touch(land, "Raise", 0, 0, 5, 1, 0, 0, "Soft");
        Assert.False(w.IsEmpty);
        Assert.Equal(1, land.Heights[64 * 129 + 64], 3);            // середина — в полную силу
        Assert.Equal(0, land.Heights[0]);                             // угол не задет
    }

    [Fact]
    public void Paint_moves_the_layer_toward_full()
    {
        var land = Flat();
        TerrainBrush.Touch(land, "Paint", 0, 0, 5, 1, 0, 2, "Soft");
        Assert.Equal(255, land.Paint[(64 * 129 + 64) * TerrainData.Layers + 2]);
    }

    [Fact]
    public void Text_round_trips_and_neighbours_weld()
    {
        var (a, b) = (Flat(), Flat(50));
        TerrainBrush.Touch(a, "Raise", 24, 0, 6, 2, 0, 0, "Soft");     // у правого края a
        var touched = LandWeld.Weld(new Dictionary<string, LandGrid> { ["a"] = a, ["b"] = b }, ["a"]);
        Assert.Equal(["a", "b"], touched.Order());
        Assert.Equal(a.Heights[64 * 129 + 128], b.Heights[64 * 129]);  // общий край — один
        var text = TerrainBrush.HeightsText(a, "", new BrushWindow(0, 129, 0, 129));
        Assert.Equal(a.Heights, TerrainData.Heights(text, 129));
    }

    [Fact]
    public void Brush_outside_changes_nothing()
    {
        var land = Flat();
        Assert.True(TerrainBrush.Touch(land, "Smooth", 500, -500, 10, 1, 0, 0, "Soft").IsEmpty);
        Assert.All(land.Heights, h => Assert.Equal(0, h));
    }

    [Fact]
    public void Only_touched_bands_are_repacked_and_old_text_is_read()
    {
        var land = new LandGrid(new float[257 * 257], new byte[257 * 257 * TerrainData.Layers], 257, 100, 0, 0, 0);
        var before = TerrainBrush.HeightsText(land, "", new BrushWindow(0, 257, 0, 257));
        var w = TerrainBrush.Touch(land, "Raise", -45, -45, 3, 10, 0, 0, "Soft");      // угол: только первая полоса
        var after = TerrainBrush.HeightsText(land, before, w);
        var (was, now) = (before.Split(','), after.Split(','));
        Assert.NotEqual(was[0], now[0]);
        Assert.Equal(was[1..], now[1..]);
        Assert.True(TerrainData.Heights(after, 257).Max() > 9);
    }

    [Fact]
    public void Shapes_differ()
    {
        var land = Flat();
        var w = TerrainBrush.Window(land, 0, 0, 10);
        double Sum(string shape) => TerrainBrush.Falloff(land, 0, 0, 10, w, shape).Sum();
        Assert.True(Sum("Hard") > Sum("Soft") && Sum("Soft") > Sum("Noise") && Sum("Noise") > 0);
    }
}
