namespace PG.Components;

/// <summary>
/// Готовые наборы значений Sky — кнопки над полями в «Свойствах». Набор — поле [ComponentPreset]: имя поля компонента → значение.
/// Новый набор — ещё одно поле; кнопка появится после сборки движка.
/// </summary>
public static class SkyPresets
{
    [ComponentPreset("Sky", "day")]
    public static readonly Dictionary<string, object> Day = new()
    {
        ["TopColor"] = "#3d7fe0",
        ["HorizonColor"] = "#cfe4f5",
        ["GroundColor"] = "#7a7f86",
        ["Intensity"] = 1,
    };

    [ComponentPreset("Sky", "sunset")]
    public static readonly Dictionary<string, object> Sunset = new()
    {
        ["TopColor"] = "#4a4a8c",
        ["HorizonColor"] = "#ff9d5c",
        ["GroundColor"] = "#5c4038",
        ["Intensity"] = 0.9f,
    };

    [ComponentPreset("Sky", "night")]
    public static readonly Dictionary<string, object> Night = new()
    {
        ["TopColor"] = "#05081c",
        ["HorizonColor"] = "#1b2550",
        ["GroundColor"] = "#080a14",
        ["Intensity"] = 0.5f,
    };

    [ComponentPreset("Sky", "magic")]
    public static readonly Dictionary<string, object> Magic = new()
    {
        ["TopColor"] = "#6a3fc0",
        ["HorizonColor"] = "#ff9ee0",
        ["GroundColor"] = "#4a3a6a",
        ["Intensity"] = 1,
    };
}
