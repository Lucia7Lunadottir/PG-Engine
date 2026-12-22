using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент PostProcessing в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("render")]
public struct PostProcessing
{
    [Choice("Off", "Low", "Half", "Full")]
    public string Reflections;

    [Header("Exposure and Color")]
    [Min(-8f)]
    [Max(8f)]
    public float Exposure;

    [Default(15f)]
    [Min(-6f)]
    [Max(20f)]
    public float PhysicalExposure;

    public bool AutoExposure;

    [Min(-1f)]
    [Max(1f)]
    public float Contrast;

    [Min(-1f)]
    [Max(1f)]
    public float Brightness;

    [Header("Glow")]
    [Default(0.3f)]
    [Min(0f)]
    public float Bloom;

    [Default(1f)]
    [Min(0f)]
    public float BloomThreshold;

    [Header("Lens Effects")]
    [Min(0f)]
    [Max(1f)]
    public float Vignette;

    [Min(0f)]
    [Max(1f)]
    public float FilmGrain;

    /// <summary>Размытие в движении: 0 — нет, 1 — след за весь кадр (как затвор камеры на 360°).</summary>
    [Min(0f)]
    [Max(1f)]
    public float MotionBlur;

    [Header("Scene Effects")]
    public bool AmbientOcclusion;

    public bool DepthOfField;

    public bool LensFlare;
}
