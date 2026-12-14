using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент BoneAttach в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("hero")]
public struct BoneAttach
{
    public ObjectLink Owner;

    [Kind("bone")]
    public string Bone;

    public Vector3 Offset;

    public Vector3 Rotation;
}
