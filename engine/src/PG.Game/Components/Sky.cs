using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент Sky в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("render")]
public struct Sky
{
    [Choice("Gradient", "Panorama", "SixSides", "Cubemap")]
    public string Type;

    [Default("#3d7fe0")]
    [ShowIf("Type", "Gradient")]
    public Color TopColor;

    [Default("#cfe4f5")]
    [ShowIf("Type", "Gradient")]
    public Color HorizonColor;

    [Default("#7a7f86")]
    [ShowIf("Type", "Gradient")]
    public Color GroundColor;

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
    [ShowIf("Type", "Panorama", "SixSides", "Cubemap")]
    public float Rotation;

    [Default(1f)]
    [Min(0f)]
    public float Intensity;
}
