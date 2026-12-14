using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент Door в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("physics")]
public struct Door
{
    [Choice("Left", "Right")]
    public string Hinge;

    [Default(110f)]
    [Range(1f, 175f)]
    public float OpenAngle;

    [Default(true)]
    public bool BothWays;

    [Default(0.7f)]
    [Min(0f)]
    public float CloseForce;

    [Default(0.3f)]
    [Min(0f)]
    public float Friction;

    [Default(20f)]
    [Min(0.1f)]
    public float Mass;
}
