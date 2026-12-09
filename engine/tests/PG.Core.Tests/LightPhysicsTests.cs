using System.Numerics;
using PG.Core;
using Xunit;

namespace PG.Core.Tests;

/// <summary>Свет в настоящих величинах: температура и единицы, как в Unity HDRP.</summary>
public class LightPhysicsTests
{
    [Fact]
    public void WarmIsOrangeDaylightIsWhiteColdIsBlue()
    {
        var candle = LightPhysics.Temperature(1900);
        Assert.Equal(1, candle.X, 3);
        Assert.True(candle.Z < .2f && candle.Y < .6f);                  // свеча — оранжевая
        var day = LightPhysics.Temperature(6500);
        Assert.InRange(day.X, .95f, 1);
        Assert.InRange(day.Y, .9f, 1);
        Assert.InRange(day.Z, .93f, 1);                                 // 6500 К — почти белый
        var sky = LightPhysics.Temperature(12000);
        Assert.Equal(1, sky.Z, 3);
        Assert.True(sky.X < .8f);                                       // небо — голубое
    }

    [Fact]
    public void UnitsFollowExposure()
    {
        float sun = LightPhysics.Exposed(100000, "Lux", 15);
        Assert.Equal(sun * 2, LightPhysics.Exposed(100000, "Lux", 14), 4);      // на ступень ниже — вдвое ярче
        Assert.Equal(LightPhysics.Exposed(800 / (4 * MathF.PI), "Candela", 8), LightPhysics.Exposed(800, "Lumen", 8), 5);
        Assert.Equal(LightPhysics.Exposed(MathF.Pow(2, 7), "Candela", 8), LightPhysics.Exposed(10, "EV100", 8), 5);
        Assert.Equal(0, LightPhysics.Exposed(-5, "Lux", 15));
    }
}
