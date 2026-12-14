namespace PG.Components;

/// <summary>
/// Готовые наборы значений PostProcessing — кнопки над полями в «Свойствах». Набор — поле [ComponentPreset]: имя поля компонента → значение.
/// Новый набор — ещё одно поле; кнопка появится после сборки движка.
/// </summary>
public static class PostProcessingPresets
{
    [ComponentPreset("PostProcessing", "clean")]
    public static readonly Dictionary<string, object> Clean = new()
    {
        ["Exposure"] = 0,
        ["Contrast"] = 0,
        ["Bloom"] = 0.3f,
        ["BloomThreshold"] = 1,
        ["Vignette"] = 0,
        ["FilmGrain"] = 0,
        ["AmbientOcclusion"] = false,
    };

    [ComponentPreset("PostProcessing", "fairy")]
    public static readonly Dictionary<string, object> Fairy = new()
    {
        ["Exposure"] = 0.3f,
        ["Contrast"] = 0.1f,
        ["Bloom"] = 1.2f,
        ["BloomThreshold"] = 0.6f,
        ["Vignette"] = 0.2f,
        ["FilmGrain"] = 0,
        ["AmbientOcclusion"] = true,
    };

    [ComponentPreset("PostProcessing", "cinema")]
    public static readonly Dictionary<string, object> Cinema = new()
    {
        ["Exposure"] = 0,
        ["Contrast"] = 0.4f,
        ["Bloom"] = 0.5f,
        ["BloomThreshold"] = 0.9f,
        ["Vignette"] = 0.5f,
        ["FilmGrain"] = 0.2f,
        ["AmbientOcclusion"] = true,
    };
}
