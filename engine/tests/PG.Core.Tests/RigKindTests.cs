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

    /// <summary>Весь скелет пони PPM/2, сконвертированный из Garry's Mod (52 кости, с родителями): лишние кости с «правильными» именами — не в цепочках.</summary>
    private static readonly (string Name, string Parent)[] Gmod =
    [
        ("LrigPelvis", ""),
        ("Lrig_LEG_BL_Femur", "LrigPelvis"),
        ("Lrig_LEG_BL_Tibia", "Lrig_LEG_BL_Femur"),
        ("Lrig_LEG_BL_LargeCannon", "Lrig_LEG_BL_Tibia"),
        ("Lrig_LEG_BL_PhalanxPrima", "Lrig_LEG_BL_LargeCannon"),
        ("Lrig_LEG_BL_RearHoof", "Lrig_LEG_BL_PhalanxPrima"),
        ("Lrig_LEG_BR_Femur", "LrigPelvis"),
        ("Lrig_LEG_BR_Tibia", "Lrig_LEG_BR_Femur"),
        ("Lrig_LEG_BR_LargeCannon", "Lrig_LEG_BR_Tibia"),
        ("Lrig_LEG_BR_PhalanxPrima", "Lrig_LEG_BR_LargeCannon"),
        ("Lrig_LEG_BR_RearHoof", "Lrig_LEG_BR_PhalanxPrima"),
        ("LrigSpine1", "LrigPelvis"),
        ("LrigSpine2", "LrigSpine1"),
        ("LrigRibcage", "LrigSpine2"),
        ("Lrig_LEG_FL_Scapula", "LrigRibcage"),
        ("Lrig_LEG_FL_Humerus", "Lrig_LEG_FL_Scapula"),
        ("Lrig_LEG_FL_Radius", "Lrig_LEG_FL_Humerus"),
        ("Lrig_LEG_FL_Metacarpus", "Lrig_LEG_FL_Radius"),
        ("Lrig_LEG_FL_PhalangesManus", "Lrig_LEG_FL_Metacarpus"),
        ("Lrig_LEG_FL_FrontHoof", "Lrig_LEG_FL_PhalangesManus"),
        ("Lrig_LEG_FR_Scapula", "LrigRibcage"),
        ("Lrig_LEG_FR_Humerus", "Lrig_LEG_FR_Scapula"),
        ("Lrig_LEG_FR_Radius", "Lrig_LEG_FR_Humerus"),
        ("Lrig_LEG_FR_Metacarpus", "Lrig_LEG_FR_Radius"),
        ("Lrig_LEG_FR_PhalangesManus", "Lrig_LEG_FR_Metacarpus"),
        ("Lrig_LEG_FR_FrontHoof", "Lrig_LEG_FR_PhalangesManus"),
        ("LrigNeck1", "LrigRibcage"),
        ("LrigNeck2", "LrigNeck1"),
        ("LrigNeck3", "LrigNeck2"),
        ("LrigScull", "LrigNeck3"),
        ("Ear_L", "LrigScull"),
        ("Ear_R", "LrigScull"),
        ("Jaw", "LrigScull"),
        ("Lrigweaponbone", "LrigScull"),
        ("Mane01", "LrigScull"),
        ("Mane02", "LrigScull"),
        ("Mane03", "Mane02"),
        ("Mane03_tip", "Mane03"),
        ("Mane04", "LrigScull"),
        ("Mane05", "Mane04"),
        ("Mane06", "LrigScull"),
        ("Mane07", "Mane06"),
        ("right_hand", "LrigScull"),
        ("wing_l", "LrigRibcage"),
        ("wing_l_bat", "LrigRibcage"),
        ("wing_open_l", "LrigRibcage"),
        ("wing_open_r", "LrigRibcage"),
        ("wing_r", "LrigRibcage"),
        ("wing_r_bat", "LrigRibcage"),
        ("Tail01", "LrigPelvis"),
        ("Tail02", "Tail01"),
        ("Tail03", "Tail02"),
    ];

    [Fact]
    public void Garrys_mod_pony_whole_skeleton()
    {
        var nodes = Gmod.Select(b => new RigNode(b.Name, Array.FindIndex(Gmod, p => p.Name == b.Parent), Vector3.Zero, Quaternion.Identity, Vector3.One, true)).ToList();
        var map = RigMap.Guess(nodes);
        string[] Names(string chain) => [.. map.Of[chain].Select(i => nodes[i].Name)];
        Assert.Equal("Lrig_LEG_FR_FrontHoof", Names("RightArm")[^1]);         // не «right_hand» на черепе
        Assert.Equal(["Tail01", "Tail02", "Tail03"], Names("Tail"));
        Assert.Equal(["wing_l"], Names("LeftWing"));                          // три крыла рядом — одно, не цепочка
        Assert.Equal(["wing_r"], Names("RightWing"));                         // и то же самое справа, а не раскрытое
        Assert.Equal("Jaw", Names("Jaw").Single());
        Assert.Equal(RigMap.Pony, map.KindOf(nodes));
    }
}
