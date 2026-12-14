using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент VolumetricFog в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("render")]
public struct VolumetricFog
{
    [Default("#b8c6e0")]
    public Color Color;

    [Default(0.02f)]
    [Min(0f)]
    [Max(1f)]
    public float Density;

    [Default(2f)]
    [Min(0f)]
    public float Start;

    [Default(true)]
    public bool CoverSky;

    [Header("Light Rays")]
    [Default(true)]
    public bool LightRays;

    [Default(1f)]
    [Min(0f)]
    [Max(20f)]
    [ShowIf("LightRays", true)]
    public float RaysStrength;

    [Default(0.6f)]
    [Range(-0.95f, 0.95f)]
    [ShowIf("LightRays", true)]
    public float Anisotropy;

    [Default(60f)]
    [Min(1f)]
    [Max(1000f)]
    [ShowIf("LightRays", true)]
    public float RaysDistance;

    [Default(0.35f)]
    [Min(0f)]
    [Max(1f)]
    [ShowIf("LightRays", true)]
    public float Ambient;
}
