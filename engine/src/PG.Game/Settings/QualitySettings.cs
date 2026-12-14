using System.Numerics;

namespace PG.Settings;

/// <summary>
/// Страница «Quality» настроек проекта (ProjectSettings).
/// </summary>
[SettingsPage("project/Quality")]
public struct QualitySettings
{
    [Choice("Off", "X2", "X4", "X8")]
    [Default("X4")]
    public string Antialiasing;

    [Choice("Off", "Quality", "Balanced", "Performance")]
    public string Upscaling;

    [Choice("Off", "Low", "High")]
    [Default("High")]
    public string Shadows;

    [Default(60f)]
    [Range(10f, 240f)]
    public float ShadowsPerSecond;

    [Default(150f)]
    [Min(10f)]
    [Max(2000f)]
    public float ShadowDistance;

    [Default(true)]
    public bool Reflections;

    [Default(true)]
    public bool LiveLight;

    [Choice("Low", "Medium", "High")]
    [Default("High")]
    public string PlasmaDetail;

    [Choice("Off", "Low", "High")]
    [Default("High")]
    public string FogRays;

    [Default(1f)]
    [Range(0.1f, 4f)]
    public float Detail;

    [Default(1f)]
    [Range(0f, 2f)]
    public float Grass;

    [Default(1f)]
    [Range(0f, 2f)]
    public float Particles;

    [Default(true)]
    public bool HideBehindWalls;
}
