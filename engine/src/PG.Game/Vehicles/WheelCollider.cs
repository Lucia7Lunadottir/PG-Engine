using System.Numerics;
using PG.Core;

namespace PG;

/// <summary>
/// Колесо машины. Ставится на пустой объект внутри машины с RigidBody: туда, где у колеса ось. Колесо — луч вниз
/// с пружиной: оно держит машину, везёт, тормозит и не даёт скользить вбок. Модель колеса положи внутрь этого объекта —
/// она сама крутится, поворачивает и ходит на пружине. Из кода: <c>ref WheelCollider wheel</c>, затем
/// <c>wheel.MotorTorque = 400</c>, <c>wheel.SteerAngle = 25</c>; что с колесом сейчас — <c>wheel.IsGrounded</c>, <c>wheel.Rpm</c>.
/// </summary>
[AddComponentMenu("physics")]
public struct WheelCollider : IComponent
{
    /// <summary>Радиус колеса, метры.</summary>
    [Default(0.35f)]
    [Min(0.05f)]
    public float Radius;

    /// <summary>Масса колеса, кг: как быстро оно раскручивается в воздухе.</summary>
    [Default(20f)]
    [Min(0.1f)]
    public float Mass;

    /// <summary>Ход пружины, метры: насколько колесо может опуститься от своего места.</summary>
    [Header("Suspension")]
    [Default(0.3f)]
    [Min(0f)]
    public float SuspensionDistance;

    /// <summary>Жёсткость пружины, ньютоны на метр. Машине в тонну — около 35000 на колесо.</summary>
    [Default(35000f)]
    [Min(0f)]
    public float Spring;

    /// <summary>Гашение качки, ньютоны на метр в секунду. Мало — машина прыгает, много — едет как доска.</summary>
    [Default(4500f)]
    [Min(0f)]
    public float Damper;

    /// <summary>Сцепление вдоль: 1 — сухой асфальт, 0,3 — лёд.</summary>
    [Header("Friction")]
    [Default(1f)]
    [Min(0f)]
    public float ForwardFriction;

    /// <summary>Сцепление вбок: меньше — машину заносит.</summary>
    [Default(1f)]
    [Min(0f)]
    public float SidewaysFriction;

    /// <summary>Мотор, ньютон-метры; минус — назад.</summary>
    [Header("Control")]
    public float MotorTorque;

    /// <summary>Тормоз, ньютон-метры.</summary>
    [Min(0f)]
    public float BrakeTorque;

    /// <summary>Поворот колеса, градусы; плюс — вправо.</summary>
    [Min(-80f)]
    [Max(80f)]
    public float SteerAngle;

    /// <summary>Колесо стоит на земле.</summary>
    [HideInInspector]
    public bool IsGrounded;

    /// <summary>Обороты в минуту; минус — назад.</summary>
    [HideInInspector]
    public float Rpm;

    /// <summary>Насколько сжата пружина, метры: 0 — колесо висит.</summary>
    [HideInInspector]
    public float Compression;

    /// <summary>Где колесо касается земли и куда смотрит земля там.</summary>
    [HideInInspector]
    public Vector3 HitPoint;

    [HideInInspector]
    public Vector3 HitNormal;

    /// <summary>Скольжение: вдоль — сила, которой не хватило сцепления (0..1); вбок — скорость заноса, м/с.</summary>
    [HideInInspector]
    public float ForwardSlip;

    [HideInInspector]
    public float SidewaysSlip;

    /// <summary>Середина колеса и его поворот в мире: с пружиной, рулём и вращением.</summary>
    [HideInInspector]
    public Vector3 Center;

    [HideInInspector]
    public Quaternion Rotation;
}

/// <summary>Колёса среди компонентов движка: из сцены в объект.</summary>
public static class WheelComponents
{
    public static void AddTo(GameCode code) =>
        code.Add(new GameComponent(nameof(WheelCollider), typeof(WheelCollider), (entity, values) =>
        {
            // поправили в «Свойствах» во время игры — то, что посчитала физика, не сбрасываем
            var wheel = entity.HasComponent<WheelCollider>() ? entity.GetComponent<WheelCollider>() : new WheelCollider { Rotation = Quaternion.Identity };
            wheel.Radius = values.Float("Radius", .35f);
            wheel.Mass = values.Float("Mass", 20);
            wheel.SuspensionDistance = values.Float("SuspensionDistance", .3f);
            wheel.Spring = values.Float("Spring", 35000);
            wheel.Damper = values.Float("Damper", 4500);
            wheel.ForwardFriction = values.Float("ForwardFriction", 1);
            wheel.SidewaysFriction = values.Float("SidewaysFriction", 1);
            wheel.MotorTorque = values.Float("MotorTorque", 0);
            wheel.BrakeTorque = values.Float("BrakeTorque", 0);
            wheel.SteerAngle = values.Float("SteerAngle", 0);
            entity.AddComponent(wheel);
        }, entity => entity.RemoveComponent<WheelCollider>()));
}
