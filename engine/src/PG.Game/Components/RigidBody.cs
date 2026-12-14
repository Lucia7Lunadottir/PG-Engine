using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент RigidBody в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("physics")]
public struct RigidBody
{
    [Default(1f)]
    [Min(0f)]
    public float Mass;

    [Default(true)]
    public bool UseGravity;

    public bool Kinematic;

    public bool LockRotation;
}
