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

    /// <summary>Пони из Garry's Mod (PPM/2, github.com/dbotthepony/ppm2, size_controller.moon): так их кости названы на самом деле.</summary>
    [Fact]
    public void Garrys_mod_pony()
    {
        string[] legs(string side, bool front) => front
            ? [.. new[] { "Scapula", "Humerus", "Radius", "Metacarpus", "PhalangesManus", "FrontHoof" }.Select(b => $"Lrig_LEG_{side}_{b}")]
            : [.. new[] { "Femur", "Tibia", "LargeCannon", "PhalanxPrima", "RearHoof" }.Select(b => $"Lrig_LEG_{side}_{b}")];
        string[] names = ["LrigPelvis", "LrigSpine1", "LrigSpine2", "LrigRibcage", "LrigNeck1", "LrigNeck2", "LrigNeck3", "LrigScull", "Ear_L", "Ear_R",
            .. legs("FL", true), .. legs("FR", true), .. legs("BL", false), .. legs("BR", false)];
        var map = RigMap.Guess(Nodes(names));
        Assert.Equal(6, map.Of["LeftArm"].Length);
        Assert.Equal(6, map.Of["RightArm"].Length);
        Assert.Equal(5, map.Of["LeftLeg"].Length);
        Assert.Equal(5, map.Of["RightLeg"].Length);
        Assert.Equal(4, map.Of["Spine"].Length);
        Assert.Equal(3, map.Of["Neck"].Length);
        Assert.Single(map.Of["Head"]);
        Assert.True(map.Of.ContainsKey("LeftEar") && map.Of.ContainsKey("RightEar"));
        Assert.Equal(RigMap.Pony, map.KindOf(Nodes(names)));
    }
}
