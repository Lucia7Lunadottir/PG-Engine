using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент VatAnimation в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("crowd")]
public struct VatAnimation
{
    public string Clip;

    [Default(1f)]
    [Min(0f)]
    public float Speed;

    [Default(true)]
    public bool RandomOffset;
}
