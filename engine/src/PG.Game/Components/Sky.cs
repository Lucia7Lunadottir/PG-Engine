using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент Sky в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("render")]
public struct Sky
{
    [Choice("Gradient", "Panorama", "SixSides", "Cubemap", "Atmosphere")]
    public string Type;

    [Default("#3d7fe0")]
    [ShowIf("Type", "Gradient")]
    public Color TopColor;

    [Default("#cfe4f5")]
    [ShowIf("Type", "Gradient")]
    public Color HorizonColor;

    [Default("#7a7f86")]
    [ShowIf("Type", "Gradient", "Atmosphere")]
    public Color GroundColor;

    /// <summary>Atmosphere: дымка — 0 чистый воздух (густо-синее небо), 1 — белёсое, большой ореол у солнца.</summary>
    [Default(.3f)]
    [Min(0f)]
    [Max(1f)]
    [ShowIf("Type", "Atmosphere")]
    public float Haze;

    /// <summary>Atmosphere: сколько неба закрыто объёмными облаками — 0 нет, 0.2 кучевые, 0.5 почти пасмурно, 1 пасмурно.</summary>
    [Default(0f)]
    [Min(0f)]
    [Max(1f)]
    [ShowIf("Type", "Atmosphere")]
    public float Clouds;

    /// <summary>Atmosphere: ветер, которым плывут облака, метров в секунду.</summary>
    [Default(10f)]
    [Min(0f)]
    [Max(100f)]
    [ShowIf("Type", "Atmosphere")]
    public float Wind;

    [Asset("hdr", "png", "jpg", "jpeg")]
    [ShowIf("Type", "Panorama")]
    public TextureLink Panorama;

    [Asset("hdr", "png", "jpg", "jpeg")]
    [ShowIf("Type", "SixSides")]
    public TextureLink Right;

    [Asset("hdr", "png", "jpg", "jpeg")]
    [ShowIf("Type", "SixSides")]
    public TextureLink Left;

    [Asset("hdr", "png", "jpg", "jpeg")]
    [ShowIf("Type", "SixSides")]
    public TextureLink Up;

    [Asset("hdr", "png", "jpg", "jpeg")]
    [ShowIf("Type", "SixSides")]
    public TextureLink Down;

    [Asset("hdr", "png", "jpg", "jpeg")]
    [ShowIf("Type", "SixSides")]
    public TextureLink Front;

    [Asset("hdr", "png", "jpg", "jpeg")]
    [ShowIf("Type", "SixSides")]
    public TextureLink Back;

    [Asset("hdr", "png", "jpg", "jpeg")]
    [ShowIf("Type", "Cubemap")]
    public TextureLink Cubemap;

    [Min(-360f)]
    [Max(360f)]
    [ShowIf("Type", "Panorama", "SixSides", "Cubemap", "Atmosphere", "Gradient")]
    public float Rotation;

    /// <summary>Сила звёзд: 0 — нет. Atmosphere — видны, когда солнце за горизонтом; Gradient — когда верх неба тёмный.</summary>
    [Default(1f)]
    [Min(0f)]
    [Max(5f)]
    [ShowIf("Type", "Atmosphere", "Gradient")]
    public float Stars;

    [Default(1f)]
    [Min(0f)]
    public float Intensity;
}
