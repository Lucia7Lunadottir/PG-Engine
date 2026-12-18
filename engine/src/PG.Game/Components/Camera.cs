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

    /// <summary>Без перспективы: далёкое не мельчает. Для 2D-игр и видов сверху.</summary>
    public bool Orthographic;

    /// <summary>Половина высоты кадра в метрах: 5 — по вертикали видно 10 м.</summary>
    [Default(5f)]
    [Min(0.01f)]
    [ShowIf("Orthographic", true)]
    public float OrthographicSize;
}
