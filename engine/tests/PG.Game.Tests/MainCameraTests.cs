using System.Numerics;
using PG.Cameras;
using Xunit;

namespace PG.Game.Tests;

/// <summary>MainCamera: точка мира ↔ точка экрана, как Camera.main в Unity.</summary>
public class MainCameraTests
{
    private static World Looking()
    {
        var world = World.Current = new World(new GameCode());
        world.View = new CameraPose(new Vector3(0, 1, 10), Quaternion.Identity, 60);       // смотрит вдоль −Z
        world.ViewAspect = 2;
        world.ViewPixels = new Vector2(800, 400);
        return world;
    }

    [Fact]
    public void PointStraightAheadIsTheMiddleOfTheScreen()
    {
        using var world = Looking();
        var screen = MainCamera.WorldToScreenPoint(new Vector3(0, 1, 0));
        World.Current = null;
        Assert.Equal(400, screen.X, 2);
        Assert.Equal(200, screen.Y, 2);
        Assert.Equal(10, screen.Z, 3);
    }

    [Fact]
    public void ScreenAndWorldGoBothWays()
    {
        using var world = Looking();
        var place = new Vector3(2.5f, -0.7f, 3);
        var back = MainCamera.ScreenToWorldPoint(MainCamera.WorldToScreenPoint(place));
        var up = MainCamera.WorldToViewportPoint(new Vector3(0, 3, 0));
        bool behind = MainCamera.Sees(new Vector3(0, 1, 20));
        World.Current = null;
        Assert.True(Vector3.Distance(place, back) < 1e-3f, $"{place} → {back}");
        Assert.True(up.Y > 0.5f, "выше камеры — выше середины экрана");
        Assert.False(behind, "за спиной не видно");
    }
}
