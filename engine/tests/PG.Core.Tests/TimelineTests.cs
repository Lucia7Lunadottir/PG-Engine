using System.Numerics;
using PG.Core.Timeline;
using Xunit;

namespace PG.Core.Tests;

public class TimelineTests
{
    private const string File = """
    {"format": 1, "tracks": [
      {"id": "a", "type": "Animation", "target": "hero", "clips": [
        {"start": 0, "length": 4, "clip": "Idle.anim"}, {"start": 3, "length": 4, "clip": "Walk.anim", "offset": 0.5, "loop": false}]},
      {"id": "p", "type": "Property", "target": "lamp", "field": "Light.Intensity", "keys": [
        {"time": 0, "value": 0, "ease": "Linear"}, {"time": 2, "value": 4, "ease": "Step"}, {"time": 3, "value": 1}]},
      {"id": "s", "type": "Signal", "signals": [{"time": 1, "target": "door", "method": "Open"}, {"time": 5, "target": "door", "method": "Close"}]},
      {"id": "t", "type": "Tween", "target": "box", "clips": [{"start": 2, "length": 2, "ease": "Linear", "to": {"position": [0, 5, 0]}}]},
      {"id": "x", "type": "Something From The Future"}
    ]}
    """;

    [Fact]
    public void ReadsEveryKindItKnowsAndSkipsTheRest()
    {
        var t = TimelineFile.Read(File);
        Assert.Equal(4, t.Tracks.Count);
        Assert.Equal(7f, t.Length);          // длины нет — до конца последнего куска
        var tween = Assert.IsType<TweenTrack>(t.Tracks[3]);
        Assert.Equal(new Vector3(0, 5, 0), tween.Items[0].To!.Position);
        Assert.Null(tween.Items[0].To!.Rotation);
        Assert.Same(TimelineFile.Empty, TimelineFile.Read("not json"));
    }

    [Fact]
    public void OverlapCrossfadesAndWeightsAddUpToOne()
    {
        var track = (AnimationTrack)TimelineFile.Read(File).Tracks[0];
        var now = new List<(AnimationItem Item, float Weight)>();
        foreach (float time in new[] { 3.1f, 3.5f, 3.9f })
        {
            TimelineMath.Active(track.Items, time, now);
            Assert.Equal(2, now.Count);
            Assert.Equal(1f, now.Sum(n => n.Weight), 4);
        }
        TimelineMath.Active(track.Items, 3.5f, now);
        Assert.Equal(.5f, now[0].Weight, 4);
        TimelineMath.Active(track.Items, 1, now);
        Assert.Equal((track.Items[0], 1f), Assert.Single(now));
        Assert.Equal(.5f + 2, TimelineMath.LocalTime(track.Items[1], 5, 10), 4);
        Assert.Equal(1f, TimelineMath.LocalTime(track.Items[1] with { Loop = true }, 5.5f, 2), 4);
    }

    [Fact]
    public void KeysFollowTheirEasing()
    {
        var keys = ((PropertyTrack)TimelineFile.Read(File).Tracks[1]).Keys;
        Assert.Equal(2f, TimelineMath.Sample(keys, 1).X, 4);
        Assert.Equal(4f, TimelineMath.Sample(keys, 2.9f).X, 4);          // Step: держит до следующего
        Assert.Equal(1f, TimelineMath.Sample(keys, 10).X, 4);
        var smooth = new List<Key> { new(0, Vector3.Zero, "Smooth"), new(1, Vector3.One, "Smooth"), new(2, Vector3.Zero, "Smooth") };
        Assert.Equal(1f, TimelineMath.Sample(smooth, 1).X, 4);
        Assert.InRange(TimelineMath.Sample(smooth, .5f).X, .5f, 1f);
    }

    [Fact]
    public void SignalsFireOnceWhenTimePasses()
    {
        var signals = ((SignalTrack)TimelineFile.Read(File).Tracks[2]).Signals;
        Assert.Equal(["Open"], TimelineMath.Crossed(signals, .5f, 1).Select(s => s.Method));
        Assert.Empty(TimelineMath.Crossed(signals, 1, 1.5f));
        Assert.Equal(["Open", "Close"], TimelineMath.Crossed(signals, 0, 6).Select(s => s.Method));
        Assert.Empty(TimelineMath.Crossed(signals, 6, 2));
    }

    [Theory]
    [InlineData("Linear")]
    [InlineData("InOutCubic")]
    [InlineData("OutBack")]
    [InlineData("OutElastic")]
    [InlineData("InOutBounce")]
    public void EveryEaseStartsAtZeroAndEndsAtOne(string ease)
    {
        Assert.Equal(0f, Easing.Apply(ease, 0), 3);
        Assert.Equal(1f, Easing.Apply(ease, 1), 3);
    }

    [Fact]
    public void BackOvershoots() => Assert.True(Easing.Names.Contains("OutBack") && Easing.Apply("OutBack", .7f) > 1);

    [Fact]
    public void BlendCurveOfTheClipShapesItsWeight()
    {
        // свой переход: линейное появление за секунду и резкий уход (OutCubic) — вес идёт по этим кривым, а не по плавной
        var clip = new AnimationItem(0, 4, "walk", 0, 1, true) { BlendIn = 1, BlendOut = 1, BlendInCurve = "Linear", BlendOutCurve = "OutCubic" };
        var auto = clip with { BlendInCurve = "", BlendOutCurve = TimelineMath.AutoCurve };
        Assert.Equal(.25f, TimelineMath.Weight([clip], 0, .25f), 4);
        Assert.Equal(.15625f, TimelineMath.Weight([auto], 0, .25f), 4);                    // плавная: 3x² − 2x³
        Assert.Equal(Easing.Apply("OutCubic", .25f), TimelineMath.Weight([clip], 0, 3.75f), 4);
        Assert.Equal(1f, TimelineMath.Weight([clip], 0, 2f), 4);
        // кривая с перелётом (OutBack) вес за единицу не выводит
        Assert.InRange(TimelineMath.Blend("OutBack", .7f), 0f, 1f);
        var table = TimelineMath.BlendCurves(4);
        Assert.Equal([0f, .25f, .5f, .75f, 1f], table["Linear"]);
        Assert.Contains(TimelineMath.AutoCurve, table.Keys);
    }
}
