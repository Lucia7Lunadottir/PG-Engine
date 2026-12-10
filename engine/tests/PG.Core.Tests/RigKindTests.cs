using System.Numerics;
using PG.Core.Animation;
using Xunit;

namespace PG.Core.Tests;

/// <summary>Тип скелета угадывается сам, как Avatar при импорте: её слова 10.12 — «автоматизации нет».</summary>
public class RigKindTests
{
    private static List<RigNode> Nodes(params string[] names) => [.. names.Select((n, i) => new RigNode(n, i - 1, Vector3.Zero, Quaternion.Identity, Vector3.One, true))];

    private static string Kind(params string[] names) => RigMap.Guess(Nodes(names)).KindOf(Nodes(names));

    [Fact]
    public void Pony() => Assert.Equal(RigMap.Pony, Kind("Spine", "Neck", "Head", "Tail", "LF Upper Hoof", "LF Lower Hoof", "RF Upper Hoof", "LB Upper Hoof", "RB Upper Hoof"));

    [Fact]
    public void Human() => Assert.Equal(RigMap.Humanoid, Kind("mixamorig:Hips", "mixamorig:Spine", "mixamorig:Neck", "mixamorig:Head", "mixamorig:LeftArm", "mixamorig:LeftForeArm",
        "mixamorig:LeftHand", "mixamorig:RightArm", "mixamorig:RightHand", "mixamorig:LeftUpLeg", "mixamorig:LeftFoot", "mixamorig:RightUpLeg"));

    [Fact]
    public void Dog() => Assert.Equal(RigMap.Quadruped, Kind("Spine", "Neck", "Head", "Tail", "Front Leg.L", "Front Leg.R", "Back Leg.L", "Back Leg.R"));

    [Fact]
    public void Bird() => Assert.Equal(RigMap.Bird, Kind("Spine", "Neck", "Head", "Wing.L", "Wing.R", "Leg.L", "Leg.R"));

    [Fact]
    public void Feet_depend_on_the_kind()
    {
        Assert.Equal(4, RigMap.Feet(RigMap.Pony).Length);
        Assert.Equal(["LeftLeg", "RightLeg"], RigMap.Feet(RigMap.Humanoid));
        Assert.Contains("LeftWing", RigMap.Needs(RigMap.Bird));
    }
}
