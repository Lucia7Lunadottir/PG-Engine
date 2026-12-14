namespace PG.Components;

/// <summary>
/// Готовые наборы значений ParticleSystem — кнопки над полями в «Свойствах». Набор — поле [ComponentPreset]: имя поля компонента → значение.
/// Новый набор — ещё одно поле; кнопка появится после сборки движка.
/// </summary>
public static class ParticleSystemPresets
{
    [ComponentPreset("ParticleSystem", "fire")]
    public static readonly Dictionary<string, object> Fire = new()
    {
        ["Emission"] = "Stream",
        ["Loop"] = true,
        ["Shape"] = "Cone",
        ["Space"] = "World",
        ["Collision"] = false,
        ["Trails"] = false,
        ["Render"] = "Billboard",
        ["Simulation"] = "CPU",
        ["Wind"] = new float[] { 0f, 0f, 0f },
        ["Orbit"] = 0f,
        ["SpeedLimit"] = 0f,
        ["Drag"] = 0f,
        ["Gravity"] = 0f,
        ["Turbulence"] = 0.3f,
        ["Spin"] = 0f,
        ["Glow"] = 2.5f,
        ["Rate"] = 60f,
        ["Lifetime"] = 1.2f,
        ["Speed"] = 1.6f,
        ["StartSize"] = 0.5f,
        ["Radius"] = 0.25f,
        ["Angle"] = 10f,
        ["Blend"] = "Additive",
        ["Colors"] = new object[] { new object[] { 0f, "#ffe08a", 0f }, new object[] { 0.15f, "#ffb13c", 1f }, new object[] { 0.6f, "#ff5a1a", 0.7f }, new object[] { 1f, "#5a1206", 0f } },
        ["SizeOverLife"] = new object[] { new float[] { 0f, 0.5f }, new float[] { 0.3f, 1f }, new float[] { 1f, 0.15f } },
    };

    [ComponentPreset("ParticleSystem", "smoke")]
    public static readonly Dictionary<string, object> Smoke = new()
    {
        ["Emission"] = "Stream",
        ["Loop"] = true,
        ["Shape"] = "Cone",
        ["Space"] = "World",
        ["Collision"] = false,
        ["Trails"] = false,
        ["Render"] = "Billboard",
        ["Simulation"] = "CPU",
        ["Wind"] = new float[] { 0f, 0f, 0f },
        ["Orbit"] = 0f,
        ["SpeedLimit"] = 0f,
        ["Drag"] = 0f,
        ["Gravity"] = 0f,
        ["Turbulence"] = 0.25f,
        ["Spin"] = 25f,
        ["Glow"] = 1f,
        ["Rate"] = 20f,
        ["Lifetime"] = 4f,
        ["Speed"] = 0.8f,
        ["StartSize"] = 0.6f,
        ["Radius"] = 0.2f,
        ["Angle"] = 12f,
        ["Blend"] = "Transparent",
        ["Colors"] = new object[] { new object[] { 0f, "#6a6a6a", 0f }, new object[] { 0.15f, "#7a7a7a", 0.45f }, new object[] { 1f, "#9a9a9a", 0f } },
        ["SizeOverLife"] = new object[] { new float[] { 0f, 0.5f }, new float[] { 1f, 3f } },
    };

    [ComponentPreset("ParticleSystem", "sparks")]
    public static readonly Dictionary<string, object> Sparks = new()
    {
        ["Emission"] = "Stream",
        ["Loop"] = true,
        ["Shape"] = "Cone",
        ["Space"] = "World",
        ["Collision"] = true,
        ["Trails"] = false,
        ["Render"] = "Stretched",
        ["Simulation"] = "CPU",
        ["Wind"] = new float[] { 0f, 0f, 0f },
        ["Orbit"] = 0f,
        ["SpeedLimit"] = 0f,
        ["Drag"] = 0f,
        ["Gravity"] = 9.8f,
        ["Turbulence"] = 0f,
        ["Spin"] = 0f,
        ["Glow"] = 4f,
        ["Rate"] = 80f,
        ["Lifetime"] = 1.2f,
        ["Speed"] = 5f,
        ["StartSize"] = 0.06f,
        ["Radius"] = 0.05f,
        ["Angle"] = 35f,
        ["Bounce"] = 0.45f,
        ["Stretch"] = 0.05f,
        ["Blend"] = "Additive",
        ["Colors"] = new object[] { new object[] { 0f, "#fff2c0", 1f }, new object[] { 0.6f, "#ffae3c", 1f }, new object[] { 1f, "#ff3c0a", 0f } },
        ["SizeOverLife"] = new object[] { new float[] { 0f, 1f }, new float[] { 1f, 0.4f } },
    };

    [ComponentPreset("ParticleSystem", "magic")]
    public static readonly Dictionary<string, object> Magic = new()
    {
        ["Emission"] = "Stream",
        ["Loop"] = true,
        ["Shape"] = "Sphere",
        ["Space"] = "World",
        ["Collision"] = false,
        ["Trails"] = true,
        ["Render"] = "Billboard",
        ["Simulation"] = "CPU",
        ["Wind"] = new float[] { 0f, 0f, 0f },
        ["Orbit"] = 90f,
        ["SpeedLimit"] = 0f,
        ["Drag"] = 0f,
        ["Gravity"] = 0f,
        ["Turbulence"] = 0.5f,
        ["Spin"] = 0f,
        ["Glow"] = 3f,
        ["Rate"] = 40f,
        ["Lifetime"] = 2f,
        ["Speed"] = 0.4f,
        ["StartSize"] = 0.12f,
        ["Radius"] = 0.8f,
        ["TrailTime"] = 0.5f,
        ["TrailWidth"] = 0.4f,
        ["Blend"] = "Additive",
        ["Colors"] = new object[] { new object[] { 0f, "#9a6bff", 0f }, new object[] { 0.2f, "#c79aff", 1f }, new object[] { 0.7f, "#ff8ae0", 1f }, new object[] { 1f, "#6a3fff", 0f } },
        ["SizeOverLife"] = new object[] { new float[] { 0f, 0f }, new float[] { 0.3f, 1f }, new float[] { 1f, 0f } },
    };

    [ComponentPreset("ParticleSystem", "explosion")]
    public static readonly Dictionary<string, object> Explosion = new()
    {
        ["Emission"] = "Burst",
        ["Loop"] = false,
        ["Shape"] = "Sphere",
        ["Space"] = "World",
        ["Collision"] = false,
        ["Trails"] = false,
        ["Render"] = "Billboard",
        ["Simulation"] = "CPU",
        ["Wind"] = new float[] { 0f, 0f, 0f },
        ["Orbit"] = 0f,
        ["SpeedLimit"] = 0f,
        ["Drag"] = 3f,
        ["Gravity"] = 0f,
        ["Turbulence"] = 0f,
        ["Spin"] = 0f,
        ["Glow"] = 3f,
        ["Count"] = 120,
        ["Lifetime"] = 1.1f,
        ["Speed"] = 7f,
        ["SpeedSpread"] = 0.7f,
        ["StartSize"] = 0.4f,
        ["Radius"] = 0.2f,
        ["Blend"] = "Additive",
        ["Colors"] = new object[] { new object[] { 0f, "#fff6d8", 1f }, new object[] { 0.25f, "#ffa02c", 1f }, new object[] { 0.7f, "#a02a0c", 0.5f }, new object[] { 1f, "#1a0a06", 0f } },
        ["SizeOverLife"] = new object[] { new float[] { 0f, 0.4f }, new float[] { 0.2f, 1f }, new float[] { 1f, 0.2f } },
    };

    [ComponentPreset("ParticleSystem", "snow")]
    public static readonly Dictionary<string, object> Snow = new()
    {
        ["Emission"] = "Stream",
        ["Loop"] = true,
        ["Shape"] = "Box",
        ["Space"] = "World",
        ["Collision"] = false,
        ["Trails"] = false,
        ["Render"] = "Billboard",
        ["Simulation"] = "GPU",
        ["Wind"] = new float[] { 0f, 0f, 0f },
        ["Orbit"] = 0f,
        ["SpeedLimit"] = 0f,
        ["Drag"] = 0f,
        ["Gravity"] = 0.15f,
        ["Turbulence"] = 0.6f,
        ["Spin"] = 0f,
        ["Glow"] = 1f,
        ["Rate"] = 400f,
        ["Lifetime"] = 8f,
        ["Speed"] = 0f,
        ["StartSize"] = 0.06f,
        ["Radius"] = 10f,
        ["Blend"] = "Transparent",
        ["Colors"] = new object[] { new object[] { 0f, "#ffffff", 0f }, new object[] { 0.1f, "#ffffff", 0.9f }, new object[] { 0.9f, "#ffffff", 0.9f }, new object[] { 1f, "#ffffff", 0f } },
        ["SizeOverLife"] = new object[] { new float[] { 0f, 1f }, new float[] { 1f, 1f } },
    };
}
