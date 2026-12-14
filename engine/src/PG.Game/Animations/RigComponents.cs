using System.Numerics;
using PG.Core;
using PG.Core.Animation;

namespace PG;

/// <summary>Пружинящие кости: хвост, грива, одежда, цепочка. Вешается на персонажа или на его ребёнка: у каждого ребёнка свои настройки.</summary>
public struct SpringBone : IComponent
{
    public SpringSettings Settings;

    /// <summary>К чему прикреплён второй конец; пусто — как в анимации.</summary>
    public ObjectLink EndObject;
}

/// <summary>Во что упираются пружинящие кости персонажа: голова, шея, круп.</summary>
public struct SpringCollider : IComponent
{
    /// <summary>За какой костью следует; пусто — за самим объектом.</summary>
    public string Bone;

    public Vector3 Offset;

    /// <summary>Второй конец капсулы, от Offset; ноль — шар.</summary>
    public Vector3 Tail;

    public float Radius;
}

/// <summary>Конечность из двух костей тянется к объекту: рука к рычагу, копыто к ступеньке.</summary>
public struct TwoBoneIK : IComponent
{
    /// <summary>Конец конечности: кисть или копыто.</summary>
    public string Bone;
    public ObjectLink Target;

    /// <summary>Куда смотрит локоть или колено.</summary>
    public ObjectLink Hint;
    public float Weight;

    /// <summary>Повернуть конец так же, как цель.</summary>
    public bool Rotate;
}

/// <summary>Длинная цепочка костей тянется к объекту: шея, хвост, щупальце.</summary>
[AddComponentMenu("hero")]
public struct ChainIK : IComponent
{
    [Kind("bone")]
    public string Root;

    [Kind("bone")]
    public string Tip;
    public ObjectLink Target;
    [Default(1f)]
    [Min(0f)]
    [Max(1f)]
    public float Weight;
}

/// <summary>Кости поворачиваются к объекту: голова и шея следят за героем. Костей несколько — поворот делится между ними.</summary>
[AddComponentMenu("hero")]
public struct AimIK : IComponent
{
    [Kind("bones")]
    public string Bones;
    public ObjectLink Target;
    [Default(1f)]
    [Min(0f)]
    [Max(1f)]
    public float Weight;

    /// <summary>Дальше этого угла не поворачивается, в градусах.</summary>
    [Default(70f)]
    [Min(0f)]
    [Max(180f)]
    public float Limit;
}

/// <summary>
/// Предмет в руке, в зубах, на спине: каждый кадр встаёт к кости персонажа. Bone — имя кости или цепочки карты скелета
/// (RightArm — кисть или копыто правой передней ноги). Вторую руку к рукояти тянет TwoBoneIK с целью — дочерним объектом предмета.
/// </summary>
public struct BoneAttach : IComponent
{
    /// <summary>Чей скелет; пусто — ближайший сверху с Animator.</summary>
    public ObjectLink Owner;
    public string Bone;
    public Vector3 Offset;
    public Quaternion Turn;
}

/// <summary>
/// Скелет персонажа: какого он типа (Auto — угадать по костям) и ставить ли ноги на землю самому, без выбора костей.
/// Цепочки костей — в настройках модели; угадываются сами, править нужно, только если угадано не так.
/// </summary>
public struct CharacterRig : IComponent
{
    public string Type;
    public bool FootIK;
    public float Reach;
}

public static class RigComponents
{
    /// <summary>Что правит позу персонажа.</summary>
    public static readonly string[] Names = ["SpringBone", "TwoBoneIK", "ChainIK", "AimIK"];

    public static void AddTo(GameCode code)
    {
        code.AddComponent("SpringBone", c => new SpringBone { Settings = Read(c), EndObject = new ObjectLink(c.Text("EndObject", "")) });
        code.AddComponent("SpringCollider", ReadCollider);
        code.AddComponent("Rig", c => new CharacterRig { Type = c.Text("Type", PG.Core.Animation.RigMap.Auto), FootIK = c.Bool("FootIK", true), Reach = Math.Max(.01f, c.Float("Reach", .4f)) });
        code.AddComponent("TwoBoneIK", c => new TwoBoneIK { Bone = c.Text("Bone", ""), Target = new ObjectLink(c.Text("Target", "")), Hint = new ObjectLink(c.Text("Hint", "")), Weight = Part(c), Rotate = c.Bool("RotateLikeTarget", false) });
        code.AddComponent("ChainIK", c => new ChainIK { Root = c.Text("Root", ""), Tip = c.Text("Tip", ""), Target = new ObjectLink(c.Text("Target", "")), Weight = Part(c) });
        code.AddComponent("BoneAttach", c => new BoneAttach
        {
            Owner = new ObjectLink(c.Text("Owner", "")),
            Bone = c.Text("Bone", ""),
            Offset = c.Vector("Offset", Vector3.Zero),
            Turn = Degrees(c.Vector("Rotation", Vector3.Zero)),
        });
        code.AddComponent("AimIK", c => new AimIK { Bones = c.Text("Bones", ""), Target = new ObjectLink(c.Text("Target", "")), Weight = Part(c), Limit = Math.Clamp(c.Float("Limit", 70), 0, 180) });
    }

    /// <summary>Углы в градусах, в том же порядке, что у Transform.</summary>
    private static Quaternion Degrees(Vector3 angles)
    {
        var e = angles * (MathF.PI / 180f);
        return Quaternion.CreateFromYawPitchRoll(e.Y, e.X, e.Z);
    }

    private static float Part(ComponentReader c) => Math.Clamp(c.Float("Weight", 1), 0, 1);

    public static SpringCollider ReadCollider(ComponentReader c) => new() { Bone = c.Text("Bone", ""), Offset = c.Vector("Offset", Vector3.Zero), Tail = c.Vector("Tail", Vector3.Zero), Radius = Math.Max(0, c.Float("Radius", .05f)) };

    /// <summary>Где этот шар или капсула в мире. model — где стоит модель, own — где сам объект с компонентом.</summary>
    public static SpringShape ShapeOf(in SpringCollider c, BonePose pose, in Matrix4x4 model, in Matrix4x4 own)
    {
        int bone = c.Bone.Length > 0 ? pose.Find(c.Bone) : -1;
        var at = bone >= 0 ? pose.PlaceOf(bone) * model : own;
        float size = Math.Max(Vector3.TransformNormal(Vector3.UnitX, at).Length(), Math.Max(Vector3.TransformNormal(Vector3.UnitY, at).Length(), Vector3.TransformNormal(Vector3.UnitZ, at).Length()));
        return new SpringShape(Vector3.Transform(c.Offset, at), Vector3.Transform(c.Offset + c.Tail, at), c.Radius * size);
    }

    public static SpringSettings Read(ComponentReader c)
    {
        Vector2 Ends(string name, float root, float tip) => c.Vector2(name, new Vector2(root, tip));
        return new SpringSettings(c.Text("Bones", ""), c.Text("Exclude", ""), c.Text("End", ""), Math.Clamp(c.Float("Stiffness", .15f), 0, 1), Math.Clamp(c.Float("Damping", .08f), 0, 1), c.Float("GravityPower", .02f),
            Math.Clamp(c.Float("AngleLimit", 60), 0, 180) * MathF.PI / 180, Math.Max(0, c.Float("Radius", .02f)), c.Float("Inertia", .6f), c.Vector("Wind", Vector3.Zero),
            Ends("StiffnessRootTip", 1, .4f), Ends("DampingRootTip", .6f, 1.2f), Ends("GravityRootTip", .5f, 1.5f), Ends("RadiusRootTip", 1.2f, .6f));
    }
}
