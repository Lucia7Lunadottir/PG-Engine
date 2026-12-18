using System.Numerics;
using Friflo.Engine.ECS;

namespace PG.Simulation;

/// <summary>Модель внутри колеса и где она стоит у колеса без пружины и руля.</summary>
public readonly record struct WheelModel(Entity Model, Vector3 Position, Quaternion Rotation);

/// <summary>
/// Колёса (WheelCollider): луч вниз из места колеса, пружина толкает корпус машины, сцепление — вдоль и вбок.
/// Корпус — одно тело с RigidBody, колёса своих тел не имеют: так машина не прыгает на кочках от столкновений колёс.
/// </summary>
public sealed unsafe partial class PhysicsWorld
{
    /// <summary>Скорость заноса, при которой сцепление вбок уже полное, м/с: меньше — колесо держит мягче, без дрожи.</summary>
    private const float SlipSpeed = .5f;
    private const float Rolling = .015f;

    private sealed class Wheel(Entity entity, int car, Vector3 mount, Quaternion turn, Vector3 scale, WheelModel[] models)
    {
        public readonly Entity Entity = entity;
        public readonly int Car = car;
        public readonly Vector3 Mount = mount;
        public readonly Quaternion Turn = turn;
        public readonly Vector3 Scale = scale;
        public readonly WheelModel[] Models = models;
        public float Spin, Angle, Travel;
    }

    private readonly Dictionary<int, Wheel> wheels = [];

    /// <summary>
    /// Колесо на машине. mount и turn — место колеса относительно тела машины (в его осях, метры); scale — размер
    /// колеса в мире: модели внутри него двигаются в его единицах.
    /// </summary>
    public void AddWheel(Entity wheel, Entity car, Vector3 mount, Quaternion turn, Vector3 scale, IReadOnlyList<WheelModel> models)
    {
        if (!wheel.HasComponent<WheelCollider>()) return;
        wheels[wheel.Id] = new Wheel(wheel, car.Id, mount, turn, scale, [.. models]);
    }

    public void RemoveWheel(Entity wheel) => wheels.Remove(wheel.Id);

    private void PushWheels(float delta)
    {
        foreach (var wheel in wheels.Values)
            if (!wheel.Entity.IsNull && wheel.Entity.HasComponent<WheelCollider>()
                && byEntity.TryGetValue(wheel.Car, out int place) && bodies[place] is { Motion: Motion.Dynamic } car)
                Push(wheel, car, ref wheel.Entity.GetComponent<WheelCollider>(), delta);
    }

    private void Push(Wheel wheel, Body car, ref WheelCollider control, float delta)
    {
        var at = car.ToWorld(car.Position) + car.Offset;
        var turn = Quaternion.Normalize(car.Home.Rotation * car.Rotation);
        var mount = at + Vector3.Transform(wheel.Mount, turn);
        var mountTurn = turn * wheel.Turn;
        var steered = mountTurn * Quaternion.CreateFromAxisAngle(Vector3.UnitY, -control.SteerAngle * MathF.PI / 180);
        var up = Vector3.Transform(Vector3.UnitY, mountTurn);
        var forward = Vector3.Transform(-Vector3.UnitZ, steered);
        var side = Vector3.Transform(Vector3.UnitX, steered);
        float radius = Math.Max(.05f, control.Radius), reach = Math.Max(0, control.SuspensionDistance) + radius;
        var way = -up * reach;
        var hit = Native.pg_sweep(world, car.Id, &mount, &way, 0, car.CollidesWith);
        bool grounded = hit.Found != 0;
        bool wake = control.MotorTorque != 0 || control.BrakeTorque != 0;
        float inertia = .5f * Math.Max(.1f, control.Mass) * radius * radius;
        if (grounded)
        {
            var point = hit.Point;
            Vector3 velocity;
            Native.pg_body_point_velocity(car.Id, &point, &velocity);
            float compression = reach * (1 - hit.Fraction);
            float load = Math.Max(0, control.Spring * compression - control.Damper * Vector3.Dot(velocity, up));
            float along = Vector3.Dot(velocity, forward), across = Vector3.Dot(velocity, side);
            float wanted = control.MotorTorque / radius
                           - Math.Clamp(along / SlipSpeed, -1, 1) * (control.BrakeTorque / radius + Rolling * load);
            float grip = load * control.ForwardFriction;
            float pushed = Math.Clamp(wanted, -grip, grip);
            float sideways = -Math.Clamp(across / SlipSpeed, -1, 1) * load * control.SidewaysFriction;
            var force = up * load + forward * pushed + side * sideways;
            Native.pg_body_push(car.Id, &force, &point, wake ? 1 : 0);
            wheel.Spin = along / radius;
            wheel.Travel = reach * hit.Fraction - radius;
            (control.Compression, control.HitPoint, control.HitNormal) = (compression, hit.Point, hit.Normal);
            (control.ForwardSlip, control.SidewaysSlip) = (grip > 0 ? Math.Abs(wanted - pushed) / grip : 0, across);
        }
        else
        {
            // в воздухе мотор и тормоз крутят само колесо
            float brake = Math.Sign(wheel.Spin) * control.BrakeTorque;
            wheel.Spin += (control.MotorTorque - brake) / inertia * delta;
            if (control.BrakeTorque > 0 && Math.Abs(wheel.Spin) < control.BrakeTorque / inertia * delta) wheel.Spin = 0;
            wheel.Travel = Math.Max(0, control.SuspensionDistance);
            (control.Compression, control.HitPoint, control.HitNormal, control.ForwardSlip, control.SidewaysSlip) = (0, default, default, 0, 0);
        }
        wheel.Angle = (wheel.Angle + wheel.Spin * delta) % (2 * MathF.PI);
        control.IsGrounded = grounded;
        control.Rpm = wheel.Spin * 60 / (2 * MathF.PI);
        control.Center = mount - up * wheel.Travel;
        // вперёд — это −Z: катясь вперёд, верх колеса уходит к −Z
        control.Rotation = steered * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -wheel.Angle);
    }

    /// <summary>Модели внутри колёс: опустить на пружине, повернуть рулём и прокрутить. Сами объекты колёс стоят на месте.</summary>
    private void PoseWheelModels()
    {
        foreach (var wheel in wheels.Values)
        {
            if (wheel.Entity.IsNull || !wheel.Entity.HasComponent<WheelCollider>()) continue;
            var control = wheel.Entity.GetComponent<WheelCollider>();
            var extra = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -control.SteerAngle * MathF.PI / 180) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -wheel.Angle);
            var down = -Vector3.UnitY * wheel.Travel / Math.Max(1e-4f, wheel.Scale.Y);
            foreach (var model in wheel.Models)
            {
                if (model.Model.IsNull || !model.Model.HasComponent<Transform>()) continue;
                ref var t = ref model.Model.GetComponent<Transform>();
                (t.Position, t.Rotation) = (Vector3.Transform(model.Position, extra) + down, extra * model.Rotation);
            }
        }
    }
}
