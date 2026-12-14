using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент Grass в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("render")]
public struct Grass
{
    [Default(1)]
    [Min(0f)]
    [Max(8f)]
    public int Layer;

    [Default(4f)]
    [Min(0.01f)]
    [Max(50f)]
    public float Density;

    [Default(0.5f)]
    [Min(0.01f)]
    [Max(10f)]
    public float Height;

    [Default(0.05f)]
    [Min(0.001f)]
    [Max(2f)]
    public float Width;

    [Default(60f)]
    [Min(1f)]
    [Max(500f)]
    public float Distance;

    [Default(0.5f)]
    [Min(0f)]
    [Max(5f)]
    public float Wind;

    [Default("#294a1f")]
    public Color BottomColor;

    [Default("#8fc24f")]
    public Color TopColor;
}
