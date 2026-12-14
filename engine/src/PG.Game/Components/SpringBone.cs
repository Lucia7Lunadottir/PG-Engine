using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент SpringBone в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("hero")]
public struct SpringBone
{
    [Kind("bones")]
    public string Bones;

    [Kind("bones")]
    public string Exclude;

    [Default(0.15f)]
    [Min(0f)]
    [Max(1f)]
    public float Stiffness;

    [Default(0.08f)]
    [Min(0f)]
    [Max(1f)]
    public float Damping;

    [Default(0.02f)]
    [Min(-10f)]
    public float GravityPower;

    [Default(60f)]
    [Min(0f)]
    [Max(180f)]
    [ShowIf("End", "")]
    public float AngleLimit;

    [Default(0.02f)]
    [Min(0f)]
    public float Radius;

    [Default(0.6f)]
    [Min(0f)]
    [Max(2f)]
    public float Inertia;

    public Vector3 Wind;

    [Header("SecondEnd")]
    [Kind("bone")]
    public string End;

    [HideIf("End", "")]
    public ObjectLink EndObject;

    [Header("RootAndTip")]
    [Default(1f, 0.4f)]
    public Vector2 StiffnessRootTip;

    [Default(0.6f, 1.2f)]
    public Vector2 DampingRootTip;

    [Default(0.5f, 1.5f)]
    public Vector2 GravityRootTip;

    [Default(1.2f, 0.6f)]
    public Vector2 RadiusRootTip;
}
