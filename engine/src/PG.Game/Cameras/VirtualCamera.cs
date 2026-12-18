using System.Numerics;
using PG.Core;

namespace PG.Cameras;

/// <summary>Как камера выбирает место.</summary>
public enum PositionControl { None, Follow, OrbitalFollow, ThirdPersonFollow, PositionComposer, HardLock, SplineDolly }

/// <summary>Как камера выбирает, куда смотреть.</summary>
public enum RotationControl { None, RotationComposer, HardLookAt, PanTilt, SameAsTarget }

/// <summary>Относительно чего считается Offset.</summary>
public enum Binding { World, LockToTarget, LockToTargetNoRoll, LockToTargetOnAssign, LazyFollow }

public enum OrbitStyle { Sphere, ThreeRing }

public enum NoiseKind { None, Handheld, HandheldStrong, Shake, Earthquake }

public enum GroupFraming { None, Dolly, Zoom }

public enum BlendStyle { Cut, EaseInOut, EaseIn, EaseOut, HardIn, HardOut, Linear }

/// <summary>Настройки виртуальной камеры. Названия — как в Cinemachine, код — свой.</summary>
public sealed record VirtualCamera(string Id)
{
    public int Priority { get; init; }
    public string Follow { get; init; } = "";
    public string LookAt { get; init; } = "";
    public PositionControl Position { get; init; } = PositionControl.Follow;
    public RotationControl Rotation { get; init; } = RotationControl.RotationComposer;

    // --- место ---
    public Vector3 Offset { get; init; } = new(0, 3, 6);
    public Binding Binding { get; init; }
    public Vector3 Damping { get; init; }
    public OrbitStyle Orbit { get; init; }
    public float Radius { get; init; } = 6;
    public Vector2 TopRing { get; init; } = new(5, 2);          // высота и радиус кольца
    public Vector2 MiddleRing { get; init; } = new(2.5f, 6);
    public Vector2 BottomRing { get; init; } = new(.3f, 4);
    public Vector3 Shoulder { get; init; } = new(.5f, 0, 0);
    public float VerticalArm { get; init; } = .4f;
    public float CameraSide { get; init; } = 1;
    public float Distance { get; init; } = 5;
    public string Spline { get; init; } = "";
    public bool AutoDolly { get; init; } = true;
    public float SplinePosition { get; init; }

    // --- взгляд ---
    public Vector3 LookOffset { get; init; }
    public Vector2 Screen { get; init; }                        // где на экране держать цель: 0 — середина, ±0.5 — край
    public Vector2 DeadZone { get; init; }
    public Vector2 SoftZone { get; init; } = new(.8f, .8f);
    public float Lookahead { get; init; }
    public float AimDamping { get; init; }
    public Vector2 Tilt { get; init; } = new(-70, 70);
    public float LookSpeed { get; init; } = 1;
    public float RecenterWait { get; init; } = -1;              // меньше нуля — не возвращается
    public float RecenterTime { get; init; } = 2;

    // --- объектив и остальное ---
    public float FieldOfView { get; init; } = 60;
    public float Dutch { get; init; }
    public bool FollowZoom { get; init; }
    public float ZoomWidth { get; init; } = 4;
    public NoiseKind Noise { get; init; }
    public float NoiseAmplitude { get; init; } = 1;
    public float NoiseFrequency { get; init; } = 1;
    public bool AvoidObstacles { get; init; }
    public float ObstacleRadius { get; init; } = .2f;
    public string ConfineTo { get; init; } = "";
    public bool ConfineScreen { get; init; }

    /// <summary>Модификатор орбиты (компонент OrbitModifier): наверху и внизу свой угол обзора и сила дрожания; посередине — обычные.</summary>
    public bool ModifyByHeight { get; init; }
    public Vector2 HeightFieldOfView { get; init; } = new(60, 60);      // X — наверху, Y — внизу
    public Vector2 HeightNoise { get; init; } = Vector2.One;

    /// <summary>Доля в смешанном кадре управляющего Mixing.</summary>
    public float Weight { get; init; } = 1;
    public BlendStyle Blend { get; init; } = BlendStyle.EaseInOut;
    public float BlendTime { get; init; } = 1;

    /// <summary>Переход именно от этой камеры — свой.</summary>
    public string BlendFrom { get; init; } = "";
    public BlendStyle BlendFromStyle { get; init; } = BlendStyle.Cut;
    public float BlendFromTime { get; init; }

    /// <summary>Управляющий, чья это камера; пусто — сама по себе. И сколько секунд она снимает в последовательности.</summary>
    public string Manager { get; init; } = "";
    public float Hold { get; init; } = 2;

    /// <summary>Вместить в кадр всю группу целей: отъехать или изменить угол обзора.</summary>
    public GroupFraming Framing { get; init; }
    public float FramingSize { get; init; } = .8f;

    public static VirtualCamera Read(string id, ComponentReader c)
    {
        T Choice<T>(string name, T fallback) where T : struct, Enum => Enum.TryParse<T>(c.Text(name, ""), out var v) ? v : fallback;
        Vector2 Pair(string name, float x, float y) => new(c.Float(name + "X", x), c.Float(name + "Y", y));
        Vector2 Ring(string name, float height, float radius) => new(c.Float(name + "Height", height), Math.Max(.01f, c.Float(name + "Radius", radius)));
        return new VirtualCamera(id)
        {
            Priority = (int)c.Float("Priority", 10),
            Follow = c.Text("Follow", ""),
            LookAt = c.Text("LookAt", ""),
            Position = Choice("PositionControl", PositionControl.Follow),
            Rotation = Choice("RotationControl", RotationControl.RotationComposer),
            Offset = c.Vector("Offset", new(0, 3, 6)), Binding = Choice("Binding", Binding.World),
            Damping = Vector3.Max(Vector3.Zero, c.Vector("PositionDamping", new(.3f))),
            Orbit = Choice("OrbitStyle", OrbitStyle.Sphere), Radius = Math.Max(.01f, c.Float("Radius", 6)),
            TopRing = Ring("Top", 5, 2),
            MiddleRing = Ring("Middle", 2.5f, 6),
            BottomRing = Ring("Bottom", .3f, 4),
            Shoulder = c.Vector("ShoulderOffset", new(.5f, 0, 0)),
            VerticalArm = c.Float("VerticalArm", .4f),
            CameraSide = Math.Clamp(c.Float("CameraSide", 1), 0, 1),
            Distance = Math.Max(.01f, c.Float("CameraDistance", 5)),
            Spline = c.Text("Spline", ""),
            AutoDolly = c.Bool("AutoDolly", true),
            SplinePosition = Math.Clamp(c.Float("SplinePosition", 0), 0, 1),
            LookOffset = c.Vector("LookOffset", new(0, .5f, 0)),
            Screen = Pair("Screen", 0, 0),
            DeadZone = Vector2.Max(default, Pair("DeadZone", 0, 0)),
            SoftZone = Vector2.Max(default, Pair("SoftZone", .8f, .8f)),
            Lookahead = Math.Clamp(c.Float("Lookahead", 0), 0, 2),
            AimDamping = Math.Max(0, c.Float("AimDamping", .3f)),
            Tilt = new(c.Float("TiltMin", -70), c.Float("TiltMax", 70)), LookSpeed = c.Float("LookSpeed", 1),
            RecenterWait = c.Float("RecenterWait", -1),
            RecenterTime = Math.Max(.01f, c.Float("RecenterTime", 2)),
            FieldOfView = Math.Clamp(c.Float("FieldOfView", 60), 1, 179),
            Dutch = c.Float("Dutch", 0),
            FollowZoom = c.Bool("FollowZoom", false),
            ZoomWidth = Math.Max(.01f, c.Float("ZoomWidth", 4)),
            Noise = Choice("Noise", NoiseKind.None),
            NoiseAmplitude = Math.Max(0, c.Float("NoiseAmplitude", 1)),
            NoiseFrequency = Math.Max(0, c.Float("NoiseFrequency", 1)),
            AvoidObstacles = c.Bool("AvoidObstacles", false),
            ObstacleRadius = Math.Max(.01f, c.Float("ObstacleRadius", .2f)),
            ConfineTo = c.Text("ConfineTo", ""),
            ConfineScreen = c.Bool("ConfineScreen", false),
            Weight = Math.Max(0, c.Float("MixWeight", 1)),
            Blend = Choice("BlendStyle", BlendStyle.EaseInOut),
            BlendTime = Math.Max(0, c.Float("BlendTime", 1)),
            BlendFrom = c.Text("BlendFrom", ""),
            BlendFromStyle = Choice("BlendFromStyle", BlendStyle.Cut),
            BlendFromTime = Math.Max(0, c.Float("BlendFromTime", 0)),
            Hold = Math.Max(0, c.Float("HoldTime", 2)),
            Framing = Choice("GroupFraming", GroupFraming.None),
            FramingSize = Math.Clamp(c.Float("FramingSize", .8f), .05f, 2),
        };
    }

    /// <summary>Компонент OrbitModifier на том же объекте.</summary>
    public VirtualCamera WithModifier(ComponentReader c) => this with
    {
        ModifyByHeight = true,
        HeightFieldOfView = new(Math.Clamp(c.Float("TopFieldOfView", 60), 1, 179), Math.Clamp(c.Float("BottomFieldOfView", 60), 1, 179)),
        HeightNoise = Vector2.Max(Vector2.Zero, new(c.Float("TopNoise", 1), c.Float("BottomNoise", 1))),
    };

    public bool UsesInput => Position is PositionControl.OrbitalFollow or PositionControl.ThirdPersonFollow || Rotation == RotationControl.PanTilt;
}

/// <summary>Камера, которой управляет игрок.</summary>
public readonly record struct HeroCamera(CameraPose Pose, int Priority, float BlendTime)
{
    public const string Id = "\0hero";
}

/// <summary>Где камера, куда смотрит и какой у неё угол обзора.</summary>
public readonly record struct CameraPose(Vector3 Position, Quaternion Rotation, float FieldOfView)
{
    public static CameraPose Blend(in CameraPose a, in CameraPose b, float t) => new(
        Vector3.Lerp(a.Position, b.Position, t),
        Quaternion.Slerp(a.Rotation, b.Rotation, t),
        a.FieldOfView + (b.FieldOfView - a.FieldOfView) * t);
}
