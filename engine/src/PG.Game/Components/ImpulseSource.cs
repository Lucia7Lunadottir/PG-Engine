using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент ImpulseSource в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("render")]
public struct ImpulseSource
{
    [Default(true)]
    public bool OnTouch;

    public bool OnStart;

    [Default(1f)]
    [Min(0f)]
    public float Force;

    [Default(30f)]
    [Min(0.1f)]
    public float Radius;

    [Default(0.5f)]
    [Min(0.05f)]
    [Max(10f)]
    public float Duration;
}
