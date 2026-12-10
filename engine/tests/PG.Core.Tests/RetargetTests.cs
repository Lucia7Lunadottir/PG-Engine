using System.Numerics;
using PG.Core.Animation;
using Xunit;

namespace PG.Core.Tests;

/// <summary>Анимация одного скелета на другом: карта цепочек и сам перенос.</summary>
public class RetargetTests
{
    private static readonly string[] Pony =
    [
        "Spine", "Upper Spine", "Chest", "Upper Chest", "Neck", "Neck.001", "Neck.002", "Head", "Jaw", "L Ear", "L Ear.001", "R Eye", "L Hair",
        "LF Hip", "LF Upper Hoof", "LF Lower Hoof", "LF Lower Hoof_end", "LB Hip", "LB Upper Hoof", "LB Middle Hoof", "LB Lower Hoof",
        "L Hip Wing", "L Wing", "L Wing.001", "R Hip Wing", "Tail", "Tail.001",
    ];

    [Theory]
    [InlineData("LF Upper Hoof", "LeftArm")]
    [InlineData("LB Middle Hoof", "LeftLeg")]
    [InlineData("RB Hip", "RightLeg")]
    [InlineData("L Hip Wing", "LeftWing")]
    [InlineData("Neck.001", "Neck")]
    [InlineData("Upper Chest", "Spine")]
    [InlineData("LF Lower Hoof_end", null)]
    [InlineData("L Hair.002", null)]
    [InlineData("mixamorig:LeftUpLeg", "LeftLeg")]
    [InlineData("mixamorig:LeftForeArm", "LeftArm")]
    [InlineData("mixamorig:LeftHandIndex1", null)]
    [InlineData("mixamorig:Hips", "Spine")]
    [InlineData("Thigh.R", "RightLeg")]
    [InlineData("upperarm_l", "LeftArm")]
    [InlineData("Lrig_LEG_FL_Humerus", "LeftArm")]
    [InlineData("Lrig_LEG_BR_Femur", "RightLeg")]
    [InlineData("Lrig_LEG_BL_LargeCannon", "LeftLeg")]
    [InlineData("LrigScull", "Head")]
    [InlineData("LrigNeck2", "Neck")]
    [InlineData("LrigRibcage", "Spine")]
    [InlineData("Metacarpus.R", "RightArm")]
    [InlineData("Hock_L", "LeftLeg")]
    [InlineData("Pastern.FL", "LeftArm")]
    public void GuessesChains(string bone, string? chain) => Assert.Equal(chain, RigMap.ChainOf(bone));

    [Fact]
    public void PonyMapHasWingsAndThreeBoneHindLegs()
    {
        var nodes = Pony.Select((n, i) => new RigNode(n, i - 1, Vector3.Zero, Quaternion.Identity, Vector3.One, true)).ToList();
        var map = RigMap.Guess(nodes);
        Assert.Equal(4, map.Of["LeftLeg"].Length);
        Assert.Equal(3, map.Of["LeftArm"].Length);
        Assert.True(map.Of.ContainsKey("LeftWing") && map.Of.ContainsKey("Tail"));
        var mine = RigMap.Guess(nodes, new Dictionary<string, string> { ["Head"] = "Neck.002, Head" });
        Assert.Equal(2, mine.Of["Head"].Length);                    // её правка главнее угаданного
    }

    private static Rig Build(params (string Name, int Parent, Vector3 Position, Quaternion Rotation)[] joints)
    {
        var nodes = joints.Select(j => new RigNode(j.Name, j.Parent, j.Position, j.Rotation, Vector3.One, j.Parent >= 0 || j.Name != "Armature")).ToList();
        nodes[0] = nodes[0] with { Joint = false };
        // кость на каждый узел, без перевода вершин: Bake отдаёт прямо место узла в мире
        return new Rig(nodes, [.. nodes.Select((_, i) => new RigBone(i, Matrix4x4.Identity))], Matrix4x4.Identity);
    }

    private static Quaternion Around(Vector3 axis, float degrees) => Quaternion.CreateFromAxisAngle(axis, degrees * MathF.PI / 180);

    [Fact]
    public void HumanLegSwingMovesPonyHindLeg()
    {
        var human = Build(("Armature", -1, Vector3.Zero, Quaternion.Identity), ("Hips", 0, new(0, 1, 0), Quaternion.Identity), ("Spine", 1, new(0, .3f, 0), Quaternion.Identity),
            ("Head", 2, new(0, .5f, 0), Quaternion.Identity), ("LeftUpLeg", 1, new(.1f, 0, 0), Quaternion.Identity), ("LeftLeg", 4, new(0, -.5f, 0), Quaternion.Identity),
            ("LeftFoot", 5, new(0, -.5f, 0), Quaternion.Identity));
        // у пони кости лежат по-другому: спина повёрнута, нога из трёх частей
        var pony = Build(("Armature", -1, Vector3.Zero, Quaternion.Identity), ("Spine", 0, new(0, .6f, 0), Around(Vector3.UnitX, 90)), ("Upper Chest", 1, new(0, .4f, 0), Quaternion.Identity),
            ("Head", 2, new(0, .3f, 0), Around(Vector3.UnitX, -60)), ("LB Hip", 1, new(.1f, 0, 0), Around(Vector3.UnitX, -90)), ("LB Upper Hoof", 4, new(0, -.2f, 0), Quaternion.Identity),
            ("LB Middle Hoof", 5, new(0, -.2f, 0), Around(Vector3.UnitZ, 10)), ("LB Lower Hoof", 6, new(0, -.15f, 0), Quaternion.Identity));
        var swing = new[] { Quaternion.Identity, Around(Vector3.UnitX, 45), Around(Vector3.UnitX, 90) };
        var clip = new Clip("Kick", 2f / Clip.Rate, false, [new ClipTrack("LeftUpLeg") { Rotations = swing }]) { Source = human };

        var rest = pony.Bake(clip, 0);
        var kicked = pony.Bake(clip, clip.Frames - 1);
        Vector3 Leg(Matrix4x4[] m) => Vector3.Normalize(m[7].Translation - m[4].Translation);
        var expected = Vector3.Transform(Leg(rest), Around(Vector3.UnitX, 90));
        Assert.True(Vector3.Dot(Leg(kicked), expected) > .99f, $"{Leg(rest)} → {Leg(kicked)}, want {expected}");
        Assert.True(Vector3.Distance(rest[3].Translation, kicked[3].Translation) < 1e-3f);       // голова не трогалась
        Assert.True(Vector3.Distance(rest[1].Translation, kicked[1].Translation) < 1e-3f);       // бёдра на месте: в клипе их нет
    }

    [Fact]
    public void SameSkeletonFromAnotherFileStillGoesByNames()
    {
        var a = Build(("Armature", -1, Vector3.Zero, Quaternion.Identity), ("Hips", 0, new(0, 1, 0), Quaternion.Identity), ("Head", 1, new(0, .5f, 0), Quaternion.Identity));
        var b = Build(("Armature", -1, Vector3.Zero, Quaternion.Identity), ("Hips", 0, new(0, 1, 0), Quaternion.Identity), ("Head", 1, new(0, .5f, 0), Quaternion.Identity));
        var turn = Around(Vector3.UnitY, 30);
        var clip = new Clip("Look", 1f / Clip.Rate, false, [new ClipTrack("Head") { Rotations = [turn, turn] }]) { Source = a };
        Assert.Equal(1, b.Matches(clip));
    }
}
