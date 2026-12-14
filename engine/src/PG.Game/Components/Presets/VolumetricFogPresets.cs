namespace PG.Components;

/// <summary>
/// Готовые наборы значений VolumetricFog — кнопки над полями в «Свойствах». Набор — поле [ComponentPreset]: имя поля компонента → значение.
/// Новый набор — ещё одно поле; кнопка появится после сборки движка.
/// </summary>
public static class VolumetricFogPresets
{
    [ComponentPreset("VolumetricFog", "light")]
    public static readonly Dictionary<string, object> Light = new()
    {
        ["Color"] = "#c8d4e6",
        ["Density"] = 0.01f,
        ["Start"] = 5,
    };

    [ComponentPreset("VolumetricFog", "thick")]
    public static readonly Dictionary<string, object> Thick = new()
    {
        ["Color"] = "#b8c6e0",
        ["Density"] = 0.06f,
        ["Start"] = 1,
    };

    [ComponentPreset("VolumetricFog", "magic")]
    public static readonly Dictionary<string, object> Magic = new()
    {
        ["Color"] = "#c79ae8",
        ["Density"] = 0.03f,
        ["Start"] = 2,
    };
}
