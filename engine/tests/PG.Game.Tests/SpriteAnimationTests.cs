using Xunit;

namespace PG.Tests;

/// <summary>SpriteAnimation.Advance: кадры по времени, смена строки с первого кадра, конец без повтора.</summary>
public sealed class SpriteAnimationTests
{
    private static SpriteAnimation Four(bool loop = true) => new() { Columns = 4, Rows = 2, FramesPerSecond = 10, Loop = loop, Playing = true };

    [Fact]
    public void FramesFollowTime()
    {
        var frames = Four();
        frames.Advance(.25f);
        Assert.Equal(2, frames.Frame);
        frames.Advance(.2f);
        Assert.Equal(0, frames.Frame);          // 0,45 с — пятый кадр по кругу из четырёх
    }

    [Fact]
    public void NewRowStartsFromTheFirstFrame()
    {
        var frames = Four();
        frames.Advance(.25f);
        frames.Row = 1;
        frames.Advance(.05f);
        Assert.Equal(0, frames.Frame);
    }

    [Fact]
    public void WithoutLoopStopsOnTheLastFrame()
    {
        var frames = Four(loop: false);
        frames.Advance(1);
        Assert.Equal(3, frames.Frame);
        Assert.True(frames.Finished);
    }
}
