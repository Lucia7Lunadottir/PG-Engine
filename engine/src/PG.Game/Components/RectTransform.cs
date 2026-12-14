using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент RectTransform в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("interface")]
public struct RectTransform
{
    public Vector2 Position;

    [Default(100f, 100f)]
    public Vector2 Size;

    [Default(0.5f, 0.5f)]
    public Vector2 AnchorMin;

    [Default(0.5f, 0.5f)]
    public Vector2 AnchorMax;

    [Default(0.5f, 0.5f)]
    public Vector2 Pivot;

    [Min(-3600f)]
    [Max(3600f)]
    public float Rotation;

    [Default(1f, 1f)]
    public Vector2 Scale;
}
