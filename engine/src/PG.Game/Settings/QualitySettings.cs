using System.Numerics;

namespace PG.Settings;

/// <summary>
/// Страница «Quality» настроек проекта (ProjectSettings).
/// </summary>
[SettingsPage("project/Quality")]
public struct QualitySettings
{
    [Choice("Off", "X2", "X4", "X8", "TAA")]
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

    /// <summary>Самые чёткие отражения, какие можно: сцена просит свои (Post Processing), выше этого не будет.</summary>
    [Choice("Low", "Half", "Full")]
    [Default("Full")]
    public string ReflectionLevel;

    /// <summary>Вода: Low — гладкая, Medium — рябь от тех, кто в воде, High — ещё брызги и пузыри.</summary>
    [Choice("Low", "Medium", "High")]
    [Default("High")]
    public string Water;

    /// <summary>Общий выключатель тяжёлой обработки: выключен — нет отражений и лучей в тумане, какие бы ни были их уровни.</summary>
    [Default(true)]
    public bool PostProcessing;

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
