using Xunit;

namespace PG.Core.Tests;

/// <summary>Защита от нехватки видеопамяти: когда снижать качество, когда ждать, когда грузить картинки уменьшенными.</summary>
public sealed class VideoMemoryPressureTests
{
    private const long Mebibyte = VideoMemoryPressure.Mebibyte;

    [Fact]
    public void UnknownMemoryChangesNothing()
    {
        var pressure = new VideoMemoryPressure();
        Assert.Equal(MemoryVerdict.Unknown, pressure.Judge(null, 0));
        Assert.False(VideoMemoryPressure.Shrinks(null, 4000 * Mebibyte));
    }

    [Fact]
    public void PlentyOfMemoryIsFine()
    {
        var pressure = new VideoMemoryPressure();
        Assert.Equal(MemoryVerdict.Fine, pressure.Judge(3000 * Mebibyte, 0));
        Assert.Equal(MemoryVerdict.Fine, pressure.Judge(VideoMemoryPressure.Low, 0));
    }

    [Fact]
    public void LowMemoryLowersThenWaitsBeforeTheNextStep()
    {
        var pressure = new VideoMemoryPressure();
        long low = VideoMemoryPressure.Low - 1;
        Assert.Equal(MemoryVerdict.Lower, pressure.Judge(low, 10));
        double now = 10;
        for (int frame = 0; frame < 10; frame++)
        {
            now += 0.1;
            Assert.Equal(MemoryVerdict.Wait, pressure.Judge(low, now));
        }
        for (int frame = 0; frame < 9; frame++)
        {
            now += 0.1;
            Assert.Equal(MemoryVerdict.Wait, pressure.Judge(low, now));
        }
        Assert.Equal(MemoryVerdict.Lower, pressure.Judge(low, now + 0.2));
    }

    [Fact]
    public void LongStallAfterAStepCountsAsOneFrame()
    {
        var pressure = new VideoMemoryPressure();
        long low = VideoMemoryPressure.Low - 1;
        Assert.Equal(MemoryVerdict.Lower, pressure.Judge(low, 10));
        Assert.Equal(MemoryVerdict.Wait, pressure.Judge(low, 15));
    }

    [Fact]
    public void PicturesShrinkOnlyBelowTheFloor()
    {
        long picture = 64 * Mebibyte;
        Assert.False(VideoMemoryPressure.Shrinks(VideoMemoryPressure.Floor + picture, picture));
        Assert.True(VideoMemoryPressure.Shrinks(VideoMemoryPressure.Floor + picture - 1, picture));
    }
}
