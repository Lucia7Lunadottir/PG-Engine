using System.Numerics;
using PG.Core.Animation;
using Xunit;

namespace PG.Core.Tests;

public class SpringChainTests
{
    private const int Long = 8;
    private const float Bone = .2f;

    private static readonly SpringSettings Usual = new("B0", "", "", .15f, .08f, .02f, MathF.PI / 3, .02f, 0, Vector3.Zero, new(1, .4f), new(.6f, 1.2f), new(.5f, 1.5f), new(1.2f, .6f));

    /// <summary>Прямая цепочка костей вбок, на высоте двух метров.</summary>
    private static Rig Straight(Vector3 way)
    {
        var nodes = Enumerable.Range(0, Long).Select(i => new RigNode($"B{i}", i - 1, i == 0 ? new Vector3(0, 2, 0) : way * Bone, Quaternion.Identity, Vector3.One, true)).ToArray();
        return new Rig(nodes, Enumerable.Range(0, Long).Select(i => new RigBone(i, Matrix4x4.Identity)).ToArray(), Matrix4x4.Identity);
    }

    private static Vector3[] Run(Rig rig, SpringChain chain, float seconds, float fps, Func<float, Matrix4x4>? place = null, SpringShape[]? shapes = null, Vector3? end = null)
    {
        var bones = new Matrix4x4[Long];
        Matrix4x4 at = Matrix4x4.Identity;
        for (int i = 0; i <= seconds * fps; i++)
        {
            at = place?.Invoke(i / fps) ?? Matrix4x4.Identity;
            rig.Mix([new MixLayer()], bones, pose => chain.Step(pose, at, 1 / fps, shapes ?? [], end));
        }
        return [.. bones.Select(b => (b * at).Translation)];
    }

    private static void SameLengths(Vector3[] points)
    {
        for (int i = 1; i < points.Length; i++) Assert.Equal(Bone, (points[i] - points[i - 1]).Length(), 1e-3f);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(240)]
    public void TailSagsTheSameAtAnyFrameRate(float fps)
    {
        var points = Run(Straight(Vector3.UnitX), new SpringChain(Usual), 4, fps);
        var usual = Run(Straight(Vector3.UnitX), new SpringChain(Usual), 4, 120);
        SameLengths(points);
        Assert.True(points[^1].Y < 1.9f, $"{points[^1]}");
        Assert.True((points[^1] - usual[^1]).Length() < .06f, $"{points[^1]} {usual[^1]}");
    }

    [Fact]
    public void StaysBehindWhenRunning()
    {
        var points = Run(Straight(-Vector3.UnitY), new SpringChain(Usual with { Inertia = .6f }), 1, 60, t => Matrix4x4.CreateTranslation(t * 4, 0, 0));
        Assert.True(points[^1].X < points[0].X - .4f);
        SameLengths(points);
    }

    [Fact]
    public void AnglesAreLimited()
    {
        var points = Run(Straight(Vector3.UnitX), new SpringChain(Usual with { Gravity = 5, AngleLimit = .2f }), 2, 60);
        for (int i = 1; i + 1 < points.Length; i++)
            Assert.True(Vector3.Dot(Vector3.Normalize(points[i] - points[i - 1]), Vector3.Normalize(points[i + 1] - points[i])) > MathF.Cos(.21f));
    }

    [Fact]
    public void DoesNotGoThroughTheBody()
    {
        var body = new SpringShape(new(-1, 1.5f, 0), new(3, 1.5f, 0), .3f);
        var free = Run(Straight(Vector3.UnitX), new SpringChain(Usual with { Gravity = 2 }), 3, 60);
        var held = Run(Straight(Vector3.UnitX), new SpringChain(Usual with { Gravity = 2 }), 3, 60, shapes: [body]);
        Assert.Contains(free, p => p.Y < 1.7f);
        Assert.All(held, p => Assert.True(p.Y > 1.76f, $"{p}"));
    }

    [Fact]
    public void HangsFromBothEnds()
    {
        var settings = Usual with { End = $"B{Long - 1}", Stiffness = 0, Gravity = .08f };
        var hook = new Vector3(1, 2, 0);
        var points = Run(Straight(Vector3.UnitX), new SpringChain(settings), 6, 60, end: hook);
        Assert.True((points[^1] - hook).Length() < .02f, $"{points[^1]}");
        SameLengths(points);
        Assert.True(points[Long / 2].Y < 1.8f, $"{points[Long / 2]}");
        Assert.Equal(points[2].Y, points[^3].Y, .05f);             // провисла посередине, поровну
        // второй конец увезли дальше, чем хватает длины: цепочка вытянулась к нему и не порвалась
        var far = Run(Straight(Vector3.UnitX), new SpringChain(settings), 3, 60, end: new Vector3(0, 2, 9));
        SameLengths(far);
        Assert.True(far[^1].Z > Bone * (Long - 1) * .98f);
    }

    [Fact]
    public void FollowsTurnedAndScaledModelAndSurvivesTeleport()
    {
        var chain = new SpringChain(Usual with { Gravity = 0 });
        var place = Matrix4x4.CreateScale(2) * Matrix4x4.CreateRotationY(1) * Matrix4x4.CreateTranslation(50, 3, 0);
        var points = Run(Straight(Vector3.UnitX), chain, 1, 60, t => t < .5f ? Matrix4x4.Identity : place);
        Assert.Equal(new Vector3(50, 7, 0), points[0]);
        var expected = Vector3.Transform(new Vector3((Long - 1) * Bone, 2, 0), place);
        Assert.True((points[^1] - expected).Length() < .02f, $"{points[^1]} {expected}");
    }

    [Theory]
    [InlineData("Nope", "")]
    [InlineData("", "")]
    [InlineData("B3", "B1")]
    [InlineData("B0", "Nope")]
    public void UnknownBonesChangeNothing(string root, string end)
    {
        var points = Run(Straight(Vector3.UnitX), new SpringChain(Usual with { Bones = root, End = end, Gravity = 5 }), 1, 60);
        Assert.True((points[^1] - new Vector3((Long - 1) * Bone, 2, 0)).Length() < 1e-4f);
    }

    [Fact]
    public void LongChainReachesAndElbowLooksAtTheHint()
    {
        var bones = new Matrix4x4[Long];
        var target = new Vector3(.3f, 2.8f, .4f);
        Straight(Vector3.UnitX).Mix([new MixLayer()], bones, p => p.ReachChain("B0", $"B{Long - 1}", target, 1));
        Assert.True((bones[^1].Translation - target).Length() < .01f, $"{bones[^1].Translation}");
        SameLengths([.. bones.Select(b => b.Translation)]);
        foreach (var hint in new[] { Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ })
        {
            var at = new Vector3(Bone * 1.2f, 2, 0);
            Straight(Vector3.UnitX).Mix([new MixLayer()], bones, p => p.Reach("B2", at, 1, new Vector3(0, 2, 0) + hint * 5));
            Assert.True((bones[2].Translation - at).Length() < .01f);
            Assert.True(Vector3.Dot(bones[1].Translation - new Vector3(0, 2, 0), hint) > .1f, $"{hint} {bones[1].Translation}");
        }
    }
}
