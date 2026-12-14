using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент TwoBoneIK в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("hero")]
public struct TwoBoneIK
{
    [Kind("bone")]
    public string Bone;

    public ObjectLink Target;

    public ObjectLink Hint;

    [Default(1f)]
    [Min(0f)]
    [Max(1f)]
    public float Weight;

    public bool RotateLikeTarget;
}
