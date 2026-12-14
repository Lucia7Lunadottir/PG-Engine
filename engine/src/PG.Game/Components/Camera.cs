using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент Camera в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("render")]
public struct Camera
{
    [Default(60f)]
    [Min(1f)]
    [Max(179f)]
    public float FieldOfView;

    [Default(0.1f)]
    [Min(0.001f)]
    public float Near;

    [Default(500f)]
    [Min(1f)]
    public float Far;
}
