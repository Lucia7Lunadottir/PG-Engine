using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент VirtualCamera в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("render")]
public struct VirtualCamera
{
    [Default(10)]
    [Min(-1000f)]
    [Max(1000f)]
    public int Priority;

    public ObjectLink Follow;

    public ObjectLink LookAt;

    [Header("Position")]
    [Choice("None", "Follow", "OrbitalFollow", "ThirdPersonFollow", "PositionComposer", "HardLock", "SplineDolly")]
    [Default("Follow")]
    public string PositionControl;

    [Default(0f, 3f, 6f)]
    [ShowIf("PositionControl", "Follow")]
    public Vector3 Offset;

    [Choice("World", "LockToTarget", "LockToTargetNoRoll", "LockToTargetOnAssign", "LazyFollow")]
    [ShowIf("PositionControl", "Follow")]
    public string Binding;

    [Choice("Sphere", "ThreeRing")]
    [ShowIf("PositionControl", "OrbitalFollow")]
    public string OrbitStyle;

    [Default(6f)]
    [Min(0.01f)]
    [ShowIf("PositionControl", "OrbitalFollow")]
    [ShowIf("OrbitStyle", "Sphere")]
    public float Radius;

    [Default(5f)]
    [Min(-100f)]
    [ShowIf("PositionControl", "OrbitalFollow")]
    [ShowIf("OrbitStyle", "ThreeRing")]
    public float TopHeight;

    [Default(2f)]
    [Min(0.01f)]
    [ShowIf("PositionControl", "OrbitalFollow")]
    [ShowIf("OrbitStyle", "ThreeRing")]
    public float TopRadius;

    [Default(2.5f)]
    [Min(-100f)]
    [ShowIf("PositionControl", "OrbitalFollow")]
    [ShowIf("OrbitStyle", "ThreeRing")]
    public float MiddleHeight;

    [Default(6f)]
    [Min(0.01f)]
    [ShowIf("PositionControl", "OrbitalFollow")]
    [ShowIf("OrbitStyle", "ThreeRing")]
    public float MiddleRadius;

    [Default(0.3f)]
    [Min(-100f)]
    [ShowIf("PositionControl", "OrbitalFollow")]
    [ShowIf("OrbitStyle", "ThreeRing")]
    public float BottomHeight;

    [Default(4f)]
    [Min(0.01f)]
    [ShowIf("PositionControl", "OrbitalFollow")]
    [ShowIf("OrbitStyle", "ThreeRing")]
    public float BottomRadius;

    [Default(0.5f, 0f, 0f)]
    [ShowIf("PositionControl", "ThirdPersonFollow")]
    public Vector3 ShoulderOffset;

    [Default(0.4f)]
    [Min(-10f)]
    [Max(10f)]
    [ShowIf("PositionControl", "ThirdPersonFollow")]
    public float VerticalArm;

    [Default(1f)]
    [Min(0f)]
    [Max(1f)]
    [ShowIf("PositionControl", "ThirdPersonFollow")]
    public float CameraSide;

    [Default(5f)]
    [Min(0.01f)]
    [ShowIf("PositionControl", "ThirdPersonFollow", "PositionComposer")]
    public float CameraDistance;

    [ShowIf("PositionControl", "SplineDolly")]
    public ObjectLink Spline;

    [Default(true)]
    [ShowIf("PositionControl", "SplineDolly")]
    public bool AutoDolly;

    [Min(0f)]
    [Max(1f)]
    [ShowIf("PositionControl", "SplineDolly")]
    [ShowIf("AutoDolly", false)]
    public float SplinePosition;

    [Default(0.3f, 0.3f, 0.3f)]
    [ShowIf("PositionControl", "Follow", "OrbitalFollow", "ThirdPersonFollow", "PositionComposer", "SplineDolly")]
    public Vector3 PositionDamping;

    [Header("Rotation")]
    [Choice("None", "RotationComposer", "HardLookAt", "PanTilt", "SameAsTarget")]
    [Default("RotationComposer")]
    public string RotationControl;

    [Default(0f, 0.5f, 0f)]
    public Vector3 LookOffset;

    [Min(-0.5f)]
    [Max(0.5f)]
    [ShowIf("RotationControl", "RotationComposer")]
    public float ScreenX;

    [Min(-0.5f)]
    [Max(0.5f)]
    [ShowIf("RotationControl", "RotationComposer")]
    public float ScreenY;

    [Min(0f)]
    [Max(1f)]
    [ShowIf("RotationControl", "RotationComposer")]
    public float DeadZoneX;

    [Min(0f)]
    [Max(1f)]
    [ShowIf("RotationControl", "RotationComposer")]
    public float DeadZoneY;

    [Default(0.8f)]
    [Min(0f)]
    [Max(2f)]
    [ShowIf("RotationControl", "RotationComposer")]
    public float SoftZoneX;

    [Default(0.8f)]
    [Min(0f)]
    [Max(2f)]
    [ShowIf("RotationControl", "RotationComposer")]
    public float SoftZoneY;

    [Default(0.3f)]
    [Min(0f)]
    [Max(10f)]
    [ShowIf("RotationControl", "RotationComposer", "SameAsTarget")]
    public float AimDamping;

    [Min(0f)]
    [Max(2f)]
    [ShowIf("RotationControl", "RotationComposer")]
    public float Lookahead;

    [Default(1f)]
    [Min(0f)]
    public float LookSpeed;

    [Default(-70f)]
    [Min(-89f)]
    [Max(89f)]
    public float TiltMin;

    [Default(70f)]
    [Min(-89f)]
    [Max(89f)]
    public float TiltMax;

    [Default(-1f)]
    [Min(-1f)]
    [Max(60f)]
    [ShowIf("PositionControl", "OrbitalFollow", "ThirdPersonFollow")]
    public float RecenterWait;

    [Default(2f)]
    [Min(0.01f)]
    [Max(60f)]
    [ShowIf("PositionControl", "OrbitalFollow", "ThirdPersonFollow")]
    public float RecenterTime;

    [Header("Lens")]
    [Default(60f)]
    [Min(1f)]
    [Max(179f)]
    public float FieldOfView;

    [Min(-180f)]
    [Max(180f)]
    public float Dutch;

    public bool FollowZoom;

    [Default(4f)]
    [Min(0.01f)]
    [Max(100f)]
    [ShowIf("FollowZoom", true)]
    public float ZoomWidth;

    [Choice("None", "Handheld", "HandheldStrong", "Shake", "Earthquake")]
    public string Noise;

    [Default(1f)]
    [Min(0f)]
    [ShowIf("Noise", "Handheld", "HandheldStrong", "Shake", "Earthquake")]
    public float NoiseAmplitude;

    [Default(1f)]
    [Min(0f)]
    [ShowIf("Noise", "Handheld", "HandheldStrong", "Shake", "Earthquake")]
    public float NoiseFrequency;

    [Header("Extensions")]
    public bool AvoidObstacles;

    [Default(0.2f)]
    [Min(0.01f)]
    [Max(5f)]
    [ShowIf("AvoidObstacles", true)]
    public float ObstacleRadius;

    public ObjectLink ConfineTo;

    /// <summary>Не выпускать за коробку ConfineTo весь кадр, а не только саму камеру: края уровня в 2D.</summary>
    [ShowIf("ConfineTo", true)]
    public bool ConfineScreen;

    [Choice("None", "Dolly", "Zoom")]
    public string GroupFraming;

    [Default(0.8f)]
    [Min(0.05f)]
    [Max(2f)]
    [ShowIf("GroupFraming", "Dolly", "Zoom")]
    public float FramingSize;

    [Header("Blend")]
    [Choice("Cut", "EaseInOut", "EaseIn", "EaseOut", "HardIn", "HardOut", "Linear")]
    [Default("EaseInOut")]
    public string BlendStyle;

    [Default(1f)]
    [Min(0f)]
    [Max(30f)]
    public float BlendTime;

    [OnlyWith("VirtualCamera")]
    public ObjectLink BlendFrom;

    [Choice("Cut", "EaseInOut", "EaseIn", "EaseOut", "HardIn", "HardOut", "Linear")]
    public string BlendFromStyle;

    [Min(0f)]
    [Max(30f)]
    public float BlendFromTime;

    [Default(2f)]
    [Min(0f)]
    [Max(600f)]
    public float HoldTime;

    /// <summary>Доля этой камеры, когда управляющий смешивает своих (Mixing).</summary>
    [Default(1f)]
    [Min(0f)]
    [Max(10f)]
    public float MixWeight;
}
