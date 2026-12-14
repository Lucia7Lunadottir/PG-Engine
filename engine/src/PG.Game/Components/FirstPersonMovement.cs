using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент FirstPersonMovement в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("hero")]
[RequireComponent("CharacterController", "GravityCharacter", "JumpController", "DashController", "MovementCameraFOV")]
public struct FirstPersonMovement
{
    [Header("Move")]
    [Default(3f)]
    [Min(0f)]
    public float MoveSpeed;

    [Default(6f)]
    [Min(0f)]
    public float RunSpeed;

    [Default(true)]
    public bool UseMove;

    [Header("Camera")]
    [Default(0.9f)]
    [Min(0f)]
    [Max(3f)]
    public float LookHeight;

    [Default(1f)]
    [Min(0f)]
    public float LookSpeed;

    [Default(-89f)]
    [Min(-89f)]
    [Max(89f)]
    public float MinPitch;

    [Default(89f)]
    [Min(-89f)]
    [Max(89f)]
    public float MaxPitch;

    [Default(60f)]
    [Min(1f)]
    [Max(179f)]
    public float FieldOfView;

    [Default(true)]
    public bool HideBody;
}
