using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент SpringCollider в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("hero")]
public struct SpringCollider
{
    [Kind("bone")]
    public string Bone;

    [Default(0.05f)]
    [Min(0f)]
    public float Radius;

    public Vector3 Offset;

    public Vector3 Tail;
}
