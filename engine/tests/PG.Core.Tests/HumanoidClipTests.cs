using System.Numerics;
using PG.Core.Animation;
using Xunit;

namespace PG.Core.Tests;

/// <summary>Humanoid-клипы Unity: мышцы становятся позой человеческого скелета.</summary>
public class HumanoidClipTests
{
    private const string Cafe = "/mnt/Main/Git Projects/Sweet-Snacks-Cafe/Sweet Snacks Cafe Game/Assets/";

    /// <summary>Клип из одного кадра: мышцы и их значения, как пишет Unity.</summary>
    private static Clip Pose(params (string Muscle, float Value)[] muscles)
    {
        var text = new List<string> { "AnimationClip:", "  m_FloatCurves:" };
        foreach (var (muscle, value) in muscles)
            text.AddRange(["  - curve:", "      m_Curve:", "      - serializedVersion: 3", "        time: 0", $"        value: {value.ToString(System.Globalization.CultureInfo.InvariantCulture)}",
                           "        inSlope: 0", "        outSlope: 0", $"    attribute: {muscle}", "    path: ", "    classID: 95"]);
        return UnityClip.Read("Pose", text);
    }

    /// <summary>Где кость в мире в кадре frame (оси движка: Y вверх, Z вперёд).</summary>
    private static Vector3 Place(Clip clip, string bone, int frame = 0)
    {
        var rig = HumanoidClip.Skeleton;
        var locals = rig.PoseOf(clip, frame);
        var worlds = new Matrix4x4[rig.Nodes.Count];
        for (int i = 0; i < worlds.Length; i++)
            worlds[i] = Matrix4x4.CreateFromQuaternion(locals[i].Rotation) * Matrix4x4.CreateTranslation(locals[i].Position) * (rig.Nodes[i].Parent < 0 ? Matrix4x4.Identity : worlds[rig.Nodes[i].Parent]);
        int node = rig.Nodes.ToList().FindIndex(n => n.Name == bone);
        return worlds[node].Translation;
    }

    [Fact]
    public void Muscles_of_a_standing_pose_give_straight_legs_and_hanging_arms()
    {
        var clip = Pose(("Left Upper Leg Front-Back", .6f), ("Left Lower Leg Stretch", 1), ("Left Arm Down-Up", -.8f), ("Left Arm Front-Back", .3f), ("Left Forearm Stretch", 1), ("RootT.y", 1));
        Assert.Same(HumanoidClip.Skeleton, clip.Source);
        var (hip, knee, foot) = (Place(clip, "LeftUpperLeg"), Place(clip, "LeftLowerLeg"), Place(clip, "LeftFoot"));
        Assert.True(MathF.Abs(knee.Z - hip.Z) < .05f && MathF.Abs(foot.Z - hip.Z) < .05f, $"{hip} {knee} {foot}");
        var (shoulder, hand) = (Place(clip, "LeftUpperArm"), Place(clip, "LeftHand"));
        Assert.True(shoulder.Y - hand.Y > .45f, $"рука висит: {shoulder} {hand}");
    }

    [Fact]
    public void Front_of_the_leg_is_minus_and_a_bent_knee_goes_back()
    {
        var kick = Pose(("Left Upper Leg Front-Back", -1), ("Left Lower Leg Stretch", 1));
        Assert.True(Place(kick, "LeftLowerLeg").Z > Place(kick, "LeftUpperLeg").Z + .3f);       // минус — нога вперёд
        var bent = Pose(("Left Upper Leg Front-Back", .6f), ("Left Lower Leg Stretch", 0));
        Assert.True(Place(bent, "LeftFoot").Z < Place(bent, "LeftLowerLeg").Z - .3f);           // колено согнуто — стопа назад
    }

    [Fact]
    public void Her_sitting_clip_has_thighs_level_and_her_idle_stands()
    {
        if (!File.Exists(Cafe + "Animations/Humanoid/Sitting/Kid Sitting.anim")) return;        // её Sweet Snacks Cafe
        var sitting = UnityClip.Read("Sitting", File.ReadLines(Cafe + "Animations/Humanoid/Sitting/Kid Sitting.anim"));
        var (hip, knee, foot) = (Place(sitting, "LeftUpperLeg"), Place(sitting, "LeftLowerLeg"), Place(sitting, "LeftFoot"));
        Assert.True(knee.Z - hip.Z > .35f && MathF.Abs(knee.Y - hip.Y) < .15f, $"бедро горизонтально: {hip} {knee}");
        Assert.True(knee.Y - foot.Y > .3f, $"голень вниз: {knee} {foot}");
        Assert.True(Place(sitting, "Neck").Y - Place(sitting, "Hips").Y > .4f, "спина прямая");
        var idle = UnityClip.Read("Idle", File.ReadLines(Cafe + "UMotionExamples/Exported Animations/Idle.anim"));
        Assert.True(Place(idle, "Head").Y - Place(idle, "LeftFoot").Y > 1.3f, "стоит");
    }

    [Fact]
    public void Muscle_clip_without_bones_is_no_longer_an_error()
    {
        Assert.NotEmpty(Pose(("Spine Front-Back", .5f)).Tracks);
    }
}
