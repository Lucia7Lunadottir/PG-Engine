using PG.Core;

namespace PG.Rendering;

/// <summary>Качество картинки из окна «Настройки». Значения по умолчанию — те же, что в engine/src/PG.Game/Settings/QualitySettings.cs.</summary>
public sealed record Quality(string Antialiasing, string Shadows, bool Reflections, bool LiveLight, float Detail, float Grass, float Particles, bool HideBehindWalls, float ShadowsPerSecond, string Upscaling, string PlasmaDetail, string FogRays = "High", float ShadowDistance = 150, float ScreenScale = 1,
    string ReflectionLevel = "Full", string Water = "High", bool PostProcessing = true)
{
    /// <summary>Одно на весь движок.</summary>
    public static Quality Now { get; set; } = Read(new ComponentReader());

    public static Quality Read(ComponentReader c) => new(
        c.Text("Antialiasing", "X4"), c.Text("Shadows", "High"), c.Bool("Reflections", true), c.Bool("LiveLight", true),
        Math.Clamp(c.Float("Detail", 1), .1f, 4), Math.Clamp(c.Float("Grass", 1), 0, 2), Math.Clamp(c.Float("Particles", 1), 0, 2), c.Bool("HideBehindWalls", true), Math.Clamp(c.Float("ShadowsPerSecond", 60), 5, 1000), c.Text("Upscaling", "Off"), c.Text("PlasmaDetail", "High"), c.Text("FogRays", "High"),
        Math.Clamp(c.Float("ShadowDistance", 150), 10, 2000), Math.Clamp(c.Float("ScreenScale", 1), .25f, 1),
        c.Text("ReflectionLevel", "Full"), c.Text("Water", "High"), c.Bool("PostProcessing", true));

    /// <summary>
    /// Отражения, которые камера получит на самом деле: сцена просит свои (Post Processing → Reflections), игрок
    /// ограничивает сверху (ReflectionLevel), а «Отражения» или «Постобработка» выключены — нет совсем.
    /// </summary>
    public string ReflectionsFor(string scene) => QualityLevels.Reflections(scene, ReflectionLevel, Reflections && PostProcessing);

    /// <summary>Вода: рябь от тех, кто в ней (не Low).</summary>
    public bool WaterRipples => QualityLevels.Water(Water).Ripples;

    /// <summary>Брызги и пузыри при всплесках (High).</summary>
    public bool WaterSplashes => QualityLevels.Water(Water).Splashes;

    /// <summary>Сколько шагов по лучу взгляда проходит свет в тумане (лучи от солнца и ламп); 0 — лучей нет.</summary>
    public int FogSteps => QualityLevels.FogSteps(FogRays, PostProcessing);

    /// <summary>Во сколько раз крупнее боксы Plasma: на слабом железе их меньше.</summary>
    public float PlasmaCoarse => PlasmaDetail switch { "Low" => 2, "Medium" => 1.4f, _ => 1 };

    /// <summary>
    /// Какую часть экрана по каждой стороне рисует игра; остальное достраивает FSR. Доли те же, что у AMD.
    /// ScreenScale — разрешение, выбранное игроком в полном экране, к размеру монитора (как разрешение в полном экране Unity).
    /// </summary>
    public float Scale => ScreenScale * Upscaling switch { "Quality" => 1 / 1.5f, "Balanced" => 1 / 1.7f, "Performance" => .5f, _ => 1 };
}
