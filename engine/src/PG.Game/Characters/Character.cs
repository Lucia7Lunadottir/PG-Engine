using System.Numerics;
using PG.Core;

namespace PG;

/// <summary>Откуда смотрит игрок.</summary>
public enum PlayerView { Third, First }

/// <summary>Настройки персонажа: компоненты ThirdPersonMovement и FirstPersonMovement.</summary>
public struct Character : IComponent
{
    public PlayerView View;
    public float WalkSpeed, RunSpeed, Acceleration, AirControl, TurnTime;
    public float JumpHeight, Gravity, CoyoteTime, StepHeight, MaxSlope, PushForce;
    public float DashSpeed, DashTime, DashCooldown;
    public float Distance, LookHeight, LookSpeed, MinPitch, MaxPitch, FieldOfView, RunFieldOfView;
    public int Priority;
    public bool HideBody;

    /// <summary>Значения по умолчанию — те же, что в editor/pg_editor/data/components.json: за этим следит тест.</summary>
    public static Character Read(ComponentReader c, PlayerView view)
    {
        bool third = view == PlayerView.Third;
        return new Character
        {
            View = view,
            WalkSpeed = c.Float("WalkSpeed", 3), RunSpeed = c.Float("RunSpeed", 6), Acceleration = c.Float("Acceleration", 40),
            AirControl = c.Float("AirControl", .3f), TurnTime = c.Float("TurnTime", .1f),
            JumpHeight = c.Float("JumpHeight", 1.2f), Gravity = c.Float("Gravity", 20), CoyoteTime = c.Float("CoyoteTime", .15f),
            StepHeight = c.Float("StepHeight", .35f), MaxSlope = c.Float("MaxSlope", 50), PushForce = c.Float("PushForce", 300),
            DashSpeed = c.Float("DashSpeed", 12), DashTime = c.Float("DashTime", .2f), DashCooldown = c.Float("DashCooldown", 1),
            Distance = third ? Math.Max(0, c.Float("Distance", 5)) : 0, LookHeight = c.Float("LookHeight", .9f), LookSpeed = c.Float("LookSpeed", 1),
            MinPitch = c.Float("MinPitch", third ? -70 : -89), MaxPitch = c.Float("MaxPitch", third ? 60 : 89),
            FieldOfView = Math.Clamp(c.Float("FieldOfView", 60), 1, 179), RunFieldOfView = Math.Clamp(c.Float("RunFieldOfView", 68), 1, 179),
            Priority = (int)c.Float("Priority", 20),
            HideBody = !third && c.Bool("HideBody", true),
        };
    }
}

/// <summary>Что персонаж делает сейчас. Можно читать в своих системах: <c>in CharacterState state</c>.</summary>
public struct CharacterState : IComponent
{
    /// <summary>Скорость, метров в секунду.</summary>
    public Vector3 Velocity;

    public bool Grounded, Running, Dashing;

    /// <summary>Куда смотрит игрок, в радианах.</summary>
    public float Yaw, Pitch;

    internal bool Started, RunToggled;
    internal float AirTime, JumpWait, DashLeft, DashWait, Zoom, FieldOfView;
    internal Vector3 DashWay;
}

/// <summary>Размеры персонажа, взятые с модели. Feet — где низ ног относительно точки объекта.</summary>
public struct CharacterBody : IComponent
{
    public float Feet, Height, Radius;

    /// <summary>На сколько радиан «перёд» модели повёрнут от «переда» движка. У файлов glTF — на пол-оборота.</summary>
    public float Front;

    /// <summary>Куда смотрит лицо, в радианах вокруг вертикали.</summary>
    public readonly float Facing(in Transform t)
    {
        var forward = t.Forward;
        return MathF.Atan2(-forward.X, -forward.Z) - Front;
    }

    /// <summary>Как повернуть объект, чтобы лицо смотрело туда.</summary>
    public readonly Quaternion Face(float yaw) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw + Front);
}
