using System.Numerics;

namespace PG.Components;

/// <summary>
/// Декаль: картинка, наклеенная сверху вниз на всё, что под коробкой объекта (пол, земля, камни, дома). Трещины, лужи,
/// грязь, следы, надписи. Ложится на неподвижное; рисуется со светом, тенями и туманом, как обычная поверхность.
/// </summary>
[AddComponentMenu("render")]
public struct Decal
{
    /// <summary>Материал декали; его картинка с прозрачностью — то, что наклеится.</summary>
    [KeepShown]
    public MaterialAssetLink Material;

    [ShowIf("Material", "")]
    public TextureLink Texture;

    [Default("#ffffff")]
    [ShowIf("Material", "")]
    public Color Color;

    /// <summary>Ширина, глубина проекции (сверху вниз) и длина коробки, в метрах.</summary>
    [Default(2f, 1f, 2f)]
    public Vector3 Size;

    [Default(1f)]
    [Min(0f)]
    [Max(1f)]
    public float Opacity;

    /// <summary>Круче этого угла (к направлению декали) поверхность не красится: пол — да, стены — нет.</summary>
    [Default(70f)]
    [Min(0f)]
    [Max(90f)]
    public float AngleLimit;
}
