using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент NavAgent в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("hero")]
public struct NavAgent
{
    [Default(3.5f)]
    [Min(0f)]
    public float Speed;

    [Default(12f)]
    [Min(0.1f)]
    public float Acceleration;

    [Default(0.15f)]
    [Min(0f)]
    [Max(5f)]
    public float TurnTime;

    [Default(0.5f)]
    [Min(0f)]
    public float StoppingDistance;

    [Default(0.5f)]
    [Min(0.05f)]
    [Max(50f)]
    public float Radius;

    [Default(true)]
    public bool Avoid;

    [Default(true)]
    public bool Rotate;

    public ObjectLink Follow;

    [Min(0f)]
    public float FollowRange;
}
