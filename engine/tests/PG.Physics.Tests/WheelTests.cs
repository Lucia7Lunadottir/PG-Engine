using System.Numerics;
using Friflo.Engine.ECS;
using Xunit;

namespace PG.Simulation.Tests;

/// <summary>Машина: корпус в тонну на четырёх WheelCollider.</summary>
public sealed class WheelTests : IDisposable
{
    private readonly EntityStore store = new();
    private readonly PhysicsWorld physics = new();
    private readonly List<Entity> wheels = [];
    private Entity car;

    public void Dispose() => physics.Dispose();

    private static WheelCollider Usual() => new()
    {
        Radius = .35f, Mass = 20, SuspensionDistance = .3f, Spring = 35000, Damper = 4500, ForwardFriction = 1, SidewaysFriction = 1,
    };

    private Entity Body(BodySetup setup)
    {
        var entity = store.CreateEntity();
        entity.AddComponent(new Transform { Position = setup.Position, Rotation = Quaternion.Identity, Scale = Vector3.One });
        physics.Add(entity, setup);
        return entity;
    }

    /// <summary>Корпус 2×0,6×4 на высоте 1; колёса по углам, на 0,3 ниже середины корпуса.</summary>
    private void Build(bool withWheels = true)
    {
        Body(new BodySetup { Position = new(0, -.5f, 0), Size = new(400, 1, 400) });
        car = Body(new BodySetup { Motion = Motion.Dynamic, Position = new(0, 1, 0), Size = new(2, .6f, 4), Mass = 1000 });
        if (!withWheels) return;
        foreach (var (x, z) in new[] { (-.9f, -1.4f), (.9f, -1.4f), (-.9f, 1.4f), (.9f, 1.4f) })
        {
            var wheel = store.CreateEntity();
            wheel.AddComponent(Usual());
            physics.AddWheel(wheel, car, new(x, -.3f, z), Quaternion.Identity, Vector3.One, []);
            wheels.Add(wheel);
        }
    }

    private void Run(float seconds, Action<WheelCollider[]>? each = null)
    {
        for (float time = 0; time < seconds; time += 1f / 60)
        {
            if (each is not null)
                foreach (var wheel in wheels) each([wheel.GetComponent<WheelCollider>()]);
            physics.Step(1f / 60);
        }
    }

    private Vector3 At => car.GetComponent<Transform>().Position;

    private void Control(Action<Entity, int> change)
    {
        for (int i = 0; i < wheels.Count; i++) change(wheels[i], i);
    }

    [Fact]
    public void Without_wheels_the_body_lies_on_the_ground()
    {
        Build(withWheels: false);
        Run(2);
        Assert.InRange(At.Y, .25f, .35f);
    }

    [Fact]
    public void Stands_on_springs()
    {
        Build();
        Run(3);
        // колесо внизу на 0,3 ниже середины, радиус 0,35, пружина 0,3: под весом сжата на 0,07
        Assert.InRange(At.Y, .3f + .35f + .3f - .1f, .3f + .35f + .3f - .04f);
        Assert.All(wheels, wheel => Assert.True(wheel.GetComponent<WheelCollider>().IsGrounded));
        Assert.InRange(car.GetComponent<Velocity>().Linear.Length(), 0, .05f);
    }

    [Fact]
    public void Motor_drives_forward_and_brake_stops()
    {
        Build();
        Run(1);
        Control((wheel, _) => wheel.GetComponent<WheelCollider>().MotorTorque = 400);
        Run(3);
        Assert.True(At.Z < -3, $"проехала {At.Z}");
        Assert.InRange(At.X, -.2f, .2f);
        Assert.True(wheels[0].GetComponent<WheelCollider>().Rpm > 0);
        Control((wheel, _) =>
        {
            ref var control = ref wheel.GetComponent<WheelCollider>();
            (control.MotorTorque, control.BrakeTorque) = (0, 1500);
        });
        Run(4);
        Assert.InRange(car.GetComponent<Velocity>().Linear.Length(), 0, .1f);
    }

    [Fact]
    public void Steering_turns_right()
    {
        Build();
        Run(1);
        Control((wheel, index) =>
        {
            ref var control = ref wheel.GetComponent<WheelCollider>();
            control.MotorTorque = 300;
            if (index < 2) control.SteerAngle = 25;         // передние колёса — те, что к −Z
        });
        Run(2);
        var nose = Vector3.Transform(-Vector3.UnitZ, car.GetComponent<Transform>().Rotation);
        Assert.True(At.X > .5f, $"вправо на {At.X}");
        Assert.True(At.Z < -2, $"вперёд на {At.Z}");
        Assert.True(nose.X > .2f, $"нос смотрит {nose}");          // повернулась сама машина, а не съехала боком
    }

    [Fact]
    public void Model_inside_the_wheel_spins_and_hangs_on_the_spring()
    {
        Body(new BodySetup { Position = new(0, -.5f, 0), Size = new(400, 1, 400) });
        car = Body(new BodySetup { Motion = Motion.Dynamic, Position = new(0, 5, 0), Size = new(2, .6f, 4), Mass = 1000 });
        var wheel = store.CreateEntity();
        wheel.AddComponent(Usual() with { MotorTorque = 50 });
        var model = store.CreateEntity();
        model.AddComponent(new Transform { Rotation = Quaternion.Identity, Scale = Vector3.One });
        physics.AddWheel(wheel, car, new(0, -.3f, 0), Quaternion.Identity, Vector3.One, [new WheelModel(model, Vector3.Zero, Quaternion.Identity)]);
        physics.Step(1f / 30);
        var hanging = model.GetComponent<Transform>();
        Assert.Equal(-.3f, hanging.Position.Y, 3);              // в воздухе колесо висит на всю пружину
        Assert.NotEqual(Quaternion.Identity, hanging.Rotation);  // мотор раскрутил его
        Assert.False(wheel.GetComponent<WheelCollider>().IsGrounded);
    }
}
