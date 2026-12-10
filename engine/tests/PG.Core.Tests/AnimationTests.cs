using System.Numerics;
using PG.Core.Animation;
using Xunit;

namespace PG.Core.Tests;

public sealed class AnimationTests
{
    private static readonly ClipRange Idle = new(1, 31, 1, true), Walk = new(32, 61, 2, true), Hit = new(93, 16, .5f, false);

    [Fact]
    public void LoopedClipGoesRoundAndSingleStops()
    {
        var player = new ClipPlayer();
        player.Play(Idle, 0);
        player.Step(.5f, 1);
        Assert.Equal(16, player.Frame, 2);
        player.Step(.75f, 1);
        Assert.Equal(1 + .25f * 30, player.Frame, 2);
        player.Play(Hit, 0);
        player.Step(9, 1);
        Assert.Equal(player.Last, player.Frame);
        Assert.True(player.Ended);
    }

    [Fact]
    public void FadeIsSmoothAndNotInterrupted()
    {
        var player = new ClipPlayer();
        player.Play(Idle, 0);
        player.Step(.1f, 1);
        Assert.True(player.Play(Walk, .2f));
        Assert.Equal(1, player.Fade);
        float last = 1;
        for (int i = 0; i < 8; i++)
        {
            Assert.False(player.Play(Idle, .2f));       // переход ещё идёт
            player.Step(.02f, 1);
            Assert.True(player.Fade <= last);
            last = player.Fade;
        }
        player.Step(.1f, 1);
        Assert.Equal(0, player.Fade);
        Assert.True(player.Play(Idle, .2f));
    }

    [Fact]
    public void FramesNeverLeaveTheClip()
    {
        var player = new ClipPlayer();
        var random = new Random(1);
        ClipRange[] all = [Idle, Walk, Hit, new(0, 1, 0, true)];
        for (int i = 0; i < 5000; i++)
        {
            player.Play(all[random.Next(all.Length)], .1f, random.Next(5) == 0);
            player.Step(random.NextSingle() * .2f, random.NextSingle() * 3 - 1);
            Assert.InRange(player.Frame, player.Clip.First, player.Last);
            Assert.InRange(player.FrameBefore, 0, player.LastBefore);
            Assert.InRange(player.Fade, 0, 1);
        }
    }

    private const string Anim = """
        --- !u!74 &7400000
        AnimationClip:
          m_RotationCurves:
          - curve:
              m_Curve:
              - serializedVersion: 3
                time: 0
                value: {x: 0, y: 0, z: 0, w: 1}
                inSlope: {x: 0, y: 0, z: 0, w: 0}
                outSlope: {x: 0, y: 0, z: 0, w: 0}
              m_RotationOrder: 4
            path: Armature/Spine Bone/Very Long
              Name
          m_EulerCurves:
          - curve:
              m_Curve:
              - serializedVersion: 3
                time: 0
                value: {x: 0, y: 0, z: 0}
                inSlope: {x: 0, y: 0, z: 0}
                outSlope: {x: 0, y: 90, z: 0}
              - serializedVersion: 3
                time: 1
                value: {x: 0, y: 90, z: 0}
                inSlope: {x: 0, y: 90, z: 0}
                outSlope: {x: 0, y: 0, z: 0}
              m_RotationOrder: 4
            path: Armature/Spine Bone
          m_PositionCurves:
          - curve:
              m_Curve:
              - serializedVersion: 3
                time: 0
                value: {x: 2, y: 1e-01, z: 3}
                inSlope: {x: 0, y: 0, z: 0}
                outSlope: {x: Infinity, y: 0, z: 0}
            path: Armature
          m_FloatCurves:
          - serializedVersion: 2
            curve:
              m_Curve:
              - serializedVersion: 3
                time: 0
                value: 0
                inSlope: 100
                outSlope: 100
              - serializedVersion: 3
                time: 1
                value: 100
                inSlope: 100
                outSlope: 0
            attribute: blendShape.Close Left Eye
            path: Body
            classID: 137
          - curve:
              m_Curve:
              - time: 0
                value: 3
            attribute: m_Enabled
            path: Body
          m_AnimationClipSettings:
            m_StopTime: 1
            m_LoopTime: 1
          m_EditorCurves:
          - curve:
              m_Curve:
              - time: 0
                value: 5
            path: Nonsense
        """;

    [Fact]
    public void UnityClipIsRead()
    {
        var clip = UnityClip.Read("Walk", Anim.Split('\n'));
        Assert.True(clip is { Length: 1, Loop: true, FromUnity: true });
        Assert.Equal(["Armature/Spine Bone/Very Long Name", "Armature/Spine Bone", "Armature"], clip.Tracks.Select(t => t.Path));
        var turned = clip.Tracks[1].Rotations!;
        Assert.Equal(clip.Frames, turned.Length);
        // Unity зеркальна: поворот на 90° вправо там — на 90° влево здесь, и на полпути 45°
        Assert.True(MathF.Abs(Quaternion.Dot(turned[^1], Quaternion.CreateFromAxisAngle(Vector3.UnitY, -MathF.PI / 2))) > .9999f);
        Assert.True(MathF.Abs(Quaternion.Dot(turned[15], Quaternion.CreateFromAxisAngle(Vector3.UnitY, -MathF.PI / 4))) > .9999f);
        Assert.Equal(["Close Left Eye"], clip.Shapes.Keys);
        Assert.Equal((0f, .5f, 1f), (clip.Shapes["Close Left Eye"][0], MathF.Round(clip.Shapes["Close Left Eye"][15], 3), clip.Shapes["Close Left Eye"][^1]));
        Assert.Equal(new Vector3(-2, .1f, 3), clip.Tracks[2].Positions![7]);
    }

    /// <summary>Её 10.12: .anim — «Править» в окне «Анимация». Переведённый клип играет так же, как исходный, кадр в кадр.</summary>
    [Fact]
    public void UnityClipConvertedToPgPlaysTheSame()
    {
        var unity = UnityClip.Read("Walk", Anim.Split('\n'));
        var json = UnityClipToPg.Convert(Anim.Split('\n'));
        using var parsed = System.Text.Json.JsonDocument.Parse(json.ToJsonString());
        var pg = PgClip.Read("Walk", parsed.RootElement);
        Assert.True(pg is { Length: 1, Loop: true, FromUnity: true });
        Assert.Equal(unity.Tracks.Select(t => t.Path).Order(), pg.Tracks.Select(t => t.Path).Order());
        foreach (var track in unity.Tracks)
        {
            var mine = pg.Tracks.Single(t => t.Path == track.Path);
            for (int i = 0; i < unity.Frames; i++)
            {
                if (track.Rotations is { } r) Assert.True(MathF.Abs(Quaternion.Dot(r[i], mine.Rotations![i])) > .99999f, $"{track.Path} {i}");
                if (track.Positions is { } p) Assert.True(Vector3.Distance(p[i], mine.Positions![i]) < 1e-4f, $"{track.Path} {i}");
            }
        }
        Assert.Equal(unity.Shapes["Close Left Eye"], pg.Shapes["Close Left Eye"], (a, b) => MathF.Abs(a - b) < 1e-4f);
    }

    [Fact]
    public void QuaternionTurnsBackToAngles()
    {
        foreach (var degrees in new[] { new Vector3(10, 20, 30), new Vector3(-80, 170, -5), new Vector3(0, -179, 90) })
        {
            var r = degrees * (MathF.PI / 180);
            var q = Quaternion.CreateFromYawPitchRoll(r.Y, r.X, r.Z);
            var back = Angles.Of(q) * (MathF.PI / 180);
            Assert.True(MathF.Abs(Quaternion.Dot(q, Quaternion.CreateFromYawPitchRoll(back.Y, back.X, back.Z))) > .99999f, degrees.ToString());
        }
        Assert.Equal(new Vector3(181, 0, 0), Angles.Near(new Vector3(-179, 0, 0), new Vector3(175, 0, 0)));
    }

    /// <summary>Place — сдвиг кости от её места (как Turn — поворот от её позы); у кости одна дорожка на всё.</summary>
    [Fact]
    public void PlaceMovesBoneFromItsRestAndSharesTrackWithTurn()
    {
        using var json = System.Text.Json.JsonDocument.Parse("""{"length": 1, "tracks": [{"kind": "Turn", "target": "Head", "keys": [[0, [0, 90, 0]]]}, {"kind": "Place", "target": "Head", "keys": [[0, [0, 0, 0]], [1, [0, 2, 0]]]}]}""");
        var clip = PgClip.Read("x", json.RootElement);
        var head = Assert.Single(clip.Tracks);
        Assert.NotNull(head.Turns);
        Assert.Equal(new Vector3(0, 2, 0), head.Moves![^1]);
        Assert.False(clip.FromUnity);
    }

    [Theory]
    [InlineData("")]
    [InlineData("что угодно")]
    public void ClipWithoutBonesIsRefused(string text) =>
        Assert.Throws<InvalidDataException>(() => UnityClip.Read("x", text.Split('\n')));

    private static readonly Quaternion Up = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2);

    /// <summary>Armature -> Root -> Tip. В glTF поворот папки Armature уже внутри Root.</summary>
    private static Rig MakeRig() => new(
    [
        new("Armature", -1, Vector3.Zero, Quaternion.Identity, Vector3.One, false),
        new("Root", 0, Vector3.UnitY, Up, Vector3.One, true),
        new("Tip", 1, Vector3.UnitY, Quaternion.Identity, Vector3.One, true),
    ], [new(1, Matrix4x4.Identity), new(2, Matrix4x4.Identity)], Matrix4x4.CreateScale(2));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UnityRestPoseMatchesModel(bool armatureTrack)
    {
        Quaternion[] Still(Quaternion q) => Enumerable.Repeat(q, Clip.FramesIn(1)).ToArray();
        List<ClipTrack> tracks = [new("Armature/Root") { Rotations = Still(Quaternion.Identity) }, new("Armature/Root/Tip") { Rotations = Still(Quaternion.Identity) }];
        if (armatureTrack) tracks.Add(new("Armature") { Rotations = Still(Up) });
        var rig = MakeRig();
        var baked = rig.Bake(new Clip("x", 1, true, tracks) { FromUnity = true });
        var rest = rig.Rest();
        for (int i = 0; i < baked.Length; i++)
            Assert.True((Vector3.Transform(new(1, 2, 3), baked[i]) - Vector3.Transform(new(1, 2, 3), rest[i % 2])).Length() < 1e-4f);
    }

    /// <summary>Place двигает кость от её места: корень стоит, кончик уехал на столько же (в масштабе модели ×2).</summary>
    [Fact]
    public void PlaceOffsetsTheBone()
    {
        using var json = System.Text.Json.JsonDocument.Parse("""{"length": 1, "tracks": [{"kind": "Place", "target": "Tip", "keys": [[0, [0, 0, 1]]]}]}""");
        var rig = MakeRig();
        var baked = rig.Bake(PgClip.Read("x", json.RootElement));
        var rest = rig.Rest();
        var point = new Vector3(1, 2, 3);
        Assert.True((Vector3.Transform(point, baked[0]) - Vector3.Transform(point, rest[0])).Length() < 1e-4f);      // корень
        Assert.True(MathF.Abs((Vector3.Transform(point, baked[1]) - Vector3.Transform(point, rest[1])).Length() - 2) < 1e-3f);
    }

    [Fact]
    public void ClipOfOtherSkeletonDoesNotMatch() =>
        Assert.Equal(0, MakeRig().Matches(new Clip("x", 1, true, [new("Dragon/Wing") { Rotations = [Quaternion.Identity] }])));
}

public class TextTrackTests
{
    [Fact]
    public void ChoiceTrackChangesInSteps()
    {
        using var json = System.Text.Json.JsonDocument.Parse("""{"length": 1, "tracks": [{"kind": "Field", "target": "MeshRenderer.Material", "keys": [[0, "Red.pgmat"], [0.5, "Green.pgmat"]]}]}""");
        var clip = PG.Core.Animation.PgClip.Read("c", json.RootElement);
        var frames = clip.Texts["MeshRenderer.Material"];
        Xunit.Assert.Equal("Red.pgmat", frames[0]);
        Xunit.Assert.Equal("Red.pgmat", frames[frames.Length / 2 - 1]);
        Xunit.Assert.Equal("Green.pgmat", frames[^1]);
        Xunit.Assert.Empty(clip.Fields);
    }
}
