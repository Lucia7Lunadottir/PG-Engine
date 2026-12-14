using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент TerrainSpline в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("render")]
public struct TerrainSpline
{
    [Choice("Road", "River", "Mask")]
    public string Mode;

    public bool Closed;

    [Default(6f)]
    [Min(0.1f)]
    [Max(1000f)]
    [HideIf("Mode", "Mask")]
    public float Width;

    [Default(4f)]
    [Min(0f)]
    [Max(1000f)]
    public float Falloff;

    [Default(2f)]
    [Min(-100f)]
    [Max(100f)]
    [ShowIf("Mode", "River")]
    public float Depth;

    [Min(0f)]
    [Max(8f)]
    public int Layer;
}
