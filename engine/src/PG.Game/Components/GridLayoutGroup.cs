using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент GridLayoutGroup в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("interface")]
public struct GridLayoutGroup
{
    [Default(100f, 100f)]
    public Vector2 Cell;

    [Min(0f)]
    [Max(1000f)]
    public int Columns;

    public Vector2 Spacing;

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

    [Choice("UpperLeft", "UpperCenter", "UpperRight", "MiddleLeft", "MiddleCenter", "MiddleRight", "LowerLeft", "LowerCenter", "LowerRight")]
    public string Align;

    public bool Reverse;
}
