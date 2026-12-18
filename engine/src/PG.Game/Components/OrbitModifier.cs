namespace PG.Components;

/// <summary>
/// Модификатор орбиты виртуальной камеры (OrbitalFollow): наверху орбиты и внизу — свой угол обзора и сила дрожания,
/// посередине — те, что у самой камеры. Между ними — плавно.
/// </summary>
[AddComponentMenu("render")]
[RequireComponent("VirtualCamera")]
public struct OrbitModifier
{
    [Default(60f)]
    [Min(1f)]
    [Max(179f)]
    public float TopFieldOfView;

    [Default(60f)]
    [Min(1f)]
    [Max(179f)]
    public float BottomFieldOfView;

    [Default(1f)]
    [Min(0f)]
    [Max(10f)]
    public float TopNoise;

    [Default(1f)]
    [Min(0f)]
    [Max(10f)]
    public float BottomNoise;
}
