using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент HorizontalLayoutGroup в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("interface")]
public struct HorizontalLayoutGroup
{
    [Min(0f)]
    [Max(100000f)]
    public float Left;

    [Min(0f)]
    [Max(100000f)]
    public float Right;

    [Min(0f)]
    [Max(100000f)]
    public float Top;

    [Min(0f)]
    [Max(100000f)]
    public float Bottom;

    [Min(-10000f)]
    [Max(100000f)]
    public float Spacing;

    [Choice("UpperLeft", "UpperCenter", "UpperRight", "MiddleLeft", "MiddleCenter", "MiddleRight", "LowerLeft", "LowerCenter", "LowerRight")]
    public string Align;

    public bool ControlWidth;

    public bool ControlHeight;

    public bool ExpandWidth;

    public bool ExpandHeight;

    public bool Reverse;
}
