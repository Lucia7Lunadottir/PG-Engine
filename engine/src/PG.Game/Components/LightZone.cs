using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент LightZone в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("render")]
public struct LightZone
{
    [Choice("Light", "Darkness")]
    public string Mode;

    [Default(10f, 4f, 10f)]
    public Vector3 Size;

    [Default("#ffd27a")]
    public Color Color;

    [Default(1f)]
    [Min(0f)]
    public float Intensity;

    [Default(1f)]
    [Min(0f)]
    public float EdgeBlend;

    [Min(-100f)]
    [Max(100f)]
    public int Priority;
}
