using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент Crowd в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("crowd")]
public struct Crowd
{
    [Default(10000)]
    [Min(1f)]
    [Max(1000000f)]
    public int Count;

    [Default(50f)]
    [Min(0f)]
    public float Radius;

    [Default(3f)]
    [Min(0f)]
    public float Speed;

    [Choice("Gpu", "Cpu")]
    public string Movement;
}
