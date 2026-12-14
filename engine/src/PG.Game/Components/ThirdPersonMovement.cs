using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент ThirdPersonMovement в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("hero")]
[RequireComponent("CharacterController", "GravityCharacter", "JumpController", "DashController", "MovementCameraFOV")]
public struct ThirdPersonMovement
{
    [Header("Move")]
    [Default(3f)]
    [Min(0f)]
    public float MoveSpeed;

    [Default(6f)]
    [Min(0f)]
    public float RunSpeed;

    [Default(0.25f)]
    [Min(0f)]
    [Max(5f)]
    public float TurnSmoothTime;

    [Default(1f)]
    [Min(0f)]
    [Max(1f)]
    public float MoveFollowsBody;

    [Default(true)]
    public bool UseMove;

    [Header("Combat")]
    [Default(0.05f)]
    [Min(0f)]
    [Max(5f)]
    public float CombatReleaseDelay;

    [Default(0.15f)]
    [Min(0.01f)]
    [Max(5f)]
    public float CombatStopTime;

    [Default(0.2f)]
    [Min(0.01f)]
    [Max(5f)]
    public float CombatResumeTime;
}
