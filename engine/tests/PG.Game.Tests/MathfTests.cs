using PG;
using Xunit;

namespace PG.Game.Tests;

/// <summary>Mathf и Color ведут себя как в Unity: код оттуда переносится без сюрпризов.</summary>
public class MathfTests
{
    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(1f, 1f)]
    [InlineData(2.5f, 1.5f)]
    [InlineData(4f, 0f)]
    [InlineData(5f, 1f)]
    public void PingPongGoesThereAndBack(float t, float expected) => Assert.Equal(expected, Mathf.PingPong(t, 2), 4);

    [Fact]
    public void LerpIsClampedAndUnclampedIsNot()
    {
        Assert.Equal(10f, Mathf.Lerp(0, 10, 2));
        Assert.Equal(20f, Mathf.LerpUnclamped(0, 10, 2));
        Assert.Equal(.25f, Mathf.InverseLerp(0, 8, 2), 5);
        Assert.Equal(-.5f, Mathf.Repeat(-.5f, 1) - 1, 5);
    }

    [Fact]
    public void AnglesTakeTheShortWay()
    {
        Assert.Equal(20f, Mathf.DeltaAngle(350, 10), 4);
        Assert.Equal(0f, Mathf.LerpAngle(350, 10, .5f) % 360, 4);
        Assert.Equal(10f, Mathf.MoveTowards(0, 100, 10));
        Assert.Equal(100f, Mathf.MoveTowards(95, 100, 10));
    }

    [Fact]
    public void SmoothDampReachesTheTargetWithoutOvershoot()
    {
        float x = 0, speed = 0;
        for (int i = 0; i < 300; i++)
        {
            x = Mathf.SmoothDamp(x, 10, ref speed, .3f, 1 / 60f);
            Assert.True(x <= 10.0001f);
        }
        Assert.Equal(10f, x, 2);
    }

    [Fact]
    public void ColorsMixAndConvert()
    {
        var mid = Color.Lerp(Color.black, Color.red, .5f);
        Assert.Equal(new Color(.5f, 0, 0), mid);
        Assert.Equal("#ff8000", Color.Hex("#ff8000").ToHex());
        Assert.Equal(0f, Color.Hex("#ff800000").a);
        Color.RGBToHSV(Color.HSVToRGB(.6f, .5f, .8f), out float h, out float s, out float v);
        Assert.Equal((.6f, .5f, .8f), (MathF.Round(h, 4), MathF.Round(s, 4), MathF.Round(v, 4)));
        Color fromVector = new System.Numerics.Vector3(0, 1, 0);
        Assert.Equal(Color.green, fromVector);
    }
}
