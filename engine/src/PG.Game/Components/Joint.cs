using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент Joint в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("physics")]
public struct Joint
{
    [Choice("Fixed", "Hinge", "Slider", "Spring", "Rope")]
    public string Kind;

    public ObjectLink Connected;

    public Vector3 Anchor;

    [ShowIf("Kind", "Spring", "Rope")]
    public Vector3 ConnectedAnchor;

    [Choice("X", "Y", "Z")]
    [Default("Y")]
    [ShowIf("Kind", "Hinge", "Slider")]
    public string Axis;

    [ShowIf("Kind", "Hinge", "Slider")]
    public bool UseLimits;

    [Default(-45f)]
    [Min(-1000f)]
    [Max(1000f)]
    [ShowIf("Kind", "Hinge", "Slider")]
    [ShowIf("UseLimits", true)]
    public float Min;

    [Default(45f)]
    [Min(-1000f)]
    [Max(1000f)]
    [ShowIf("Kind", "Hinge", "Slider")]
    [ShowIf("UseLimits", true)]
    public float Max;

    [Min(0f)]
    [ShowIf("Kind", "Spring", "Rope")]
    public float Length;

    [Min(0f)]
    [Max(60f)]
    [ShowIf("Kind", "Hinge", "Slider", "Spring")]
    public float Spring;

    [Default(0.3f)]
    [Min(0f)]
    [Max(10f)]
    [ShowIf("Kind", "Hinge", "Slider", "Spring")]
    public float Damping;

    [Min(0f)]
    [ShowIf("Kind", "Hinge", "Slider")]
    public float Friction;

    [Min(0f)]
    [Max(1000000f)]
    public float BreakForce;
}
