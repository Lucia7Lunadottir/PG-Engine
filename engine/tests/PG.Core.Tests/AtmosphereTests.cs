using System.Numerics;
using PG.Core.Sky;
using Xunit;

namespace PG.Core.Tests;

/// <summary>Небо по рассеянию: днём синее, на закате рыжее у солнца, ночью тёмное.</summary>
public sealed class AtmosphereTests
{
    private const float Haze = .3f;
    private static readonly Vector3 Ground = new(.2f, .2f, .2f);
    private static readonly Vector3 Noon = Vector3.Normalize(new Vector3(.5f, 1.7f, 0));
    private static readonly Vector3 Sunset = Vector3.Normalize(new Vector3(1, .02f, 0));
    private static readonly Vector3 Midnight = Vector3.Normalize(new Vector3(1, -.3f, 0));
    private static readonly Vector3 AwayHigh = Vector3.Normalize(new Vector3(-1, 1, 0));
    private static readonly Vector3 TowardLow = Vector3.Normalize(new Vector3(1, .05f, 0));

    [Fact]
    public void DaySkyAwayFromTheSunIsBlue()
    {
        var sky = Atmosphere.Radiance(AwayHigh, Noon, Haze, Ground);
        Assert.True(sky.Z > sky.X * 2, $"{sky}");
        Assert.InRange(sky.Z, .4f, 1.5f);           // по силе — как верх неба Gradient
    }

    [Fact]
    public void SunsetNearTheSunIsRed()
    {
        var sky = Atmosphere.Radiance(TowardLow, Sunset, Haze, Ground);
        Assert.True(sky.X > sky.Z * 3, $"{sky}");
    }

    [Fact]
    public void NoonNearTheHorizonIsNotRed()
    {
        var sky = Atmosphere.Radiance(TowardLow, Noon, Haze, Ground);
        Assert.False(sky.X > sky.Z * 3, $"{sky}");          // обратная проверка: рыжее — только на закате
    }

    [Fact]
    public void NightIsDark()
    {
        var sky = Atmosphere.Radiance(Vector3.UnitY, Midnight, Haze, Ground);
        Assert.True(sky.Length() < .01f, $"{sky}");
    }

    [Fact]
    public void HazeWhitensTheSky()
    {
        var clear = Atmosphere.Radiance(TowardLow, Noon, 0, Ground);
        var hazy = Atmosphere.Radiance(TowardLow, Noon, 1, Ground);
        Assert.True(hazy.X / hazy.Z > clear.X / clear.Z, $"{clear} {hazy}");
    }

    [Fact]
    public void LightBandsFollowTheSun()
    {
        var day = Atmosphere.Bands(Noon, Haze, Ground);
        var night = Atmosphere.Bands(Midnight, Haze, Ground);
        Assert.True(day.Top.Length() > night.Top.Length() * 50, $"{day.Top} {night.Top}");
        Assert.True(day.Ground.Length() > 0);
    }

    [Fact]
    public void TableMatchesTheSky()
    {
        var table = Atmosphere.Table(Noon, Haze, Ground);
        var exact = Atmosphere.Radiance(AwayHigh, Noon, Haze, Ground);
        var near = table(AwayHigh);
        Assert.True((exact - near).Length() < exact.Length() * .15f, $"{exact} {near}");
        Assert.True(table(-Vector3.UnitY).Length() < table(Vector3.UnitY).Length());     // земля темнее неба
    }

    [Fact]
    public void SunsetLightIsRedAndNightHasNone()
    {
        var noon = Atmosphere.SunThrough(Noon, Haze);
        var sunset = Atmosphere.SunThrough(Sunset, Haze);
        Assert.True(noon.Z > .6f, $"{noon}");                       // днём свет почти белый
        Assert.True(sunset.X > sunset.Z * 5, $"{sunset}");
        Assert.Equal(System.Numerics.Vector3.Zero, Atmosphere.SunThrough(Midnight, Haze));
    }
}
