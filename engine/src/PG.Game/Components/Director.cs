using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент Director в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu]
public struct Director
{
    [Asset("pgtimeline")]
    public string Timeline;

    [Default(true)]
    public bool PlayOnAwake;

    [Choice("Hold", "Loop", "None")]
    public string Wrap;

    [Default(1f)]
    [Min(-10f)]
    [Max(10f)]
    public float Speed;
}
