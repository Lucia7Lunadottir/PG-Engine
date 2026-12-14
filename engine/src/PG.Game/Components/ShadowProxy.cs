using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент ShadowProxy в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("render")]
public struct ShadowProxy
{
    [Choice("Auto", "Box", "Sphere", "Capsule", "Tree")]
    public string Shape;

    [Default(4)]
    [Min(1f)]
    [Max(240f)]
    public int UpdateEveryFrames;

    [Default(2000f)]
    [Min(1f)]
    [Max(20000f)]
    public float MaxDistance;
}
