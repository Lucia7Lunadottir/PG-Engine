using System.Numerics;
using Friflo.Engine.ECS;
using PG.Cameras;
using PG.Core;

namespace PG;

/// <summary>Откуда смотрит игрок, если нет виртуальной камеры: из глаз или просто сзади. Настройки — у FirstPersonMovement.</summary>
public struct HeroView : IHeroPart
{
    public float LookHeight, LookSpeed, MinPitch, MaxPitch, FieldOfView;
    public bool HideBody;

    /// <summary>Куда смотрит игрок, в радианах.</summary>
    public float Yaw, Pitch;

    public bool FirstPerson;
    private bool started;
    private float zoom;

    private const float StickSpeed = 180f;      // стик отклонён до конца — градусов в секунду
    private const float CameraRadius = .2f, ZoomTime = .15f, Behind = 5, StartPitch = -.25f;

    public void Read(ComponentReader c)
    {
        LookHeight = c.Float("LookHeight", .9f);
        LookSpeed = c.Float("LookSpeed", 1);
        MinPitch = c.Float("MinPitch", FirstPerson ? -89 : -70);
        MaxPitch = c.Float("MaxPitch", FirstPerson ? 89 : 60);
        FieldOfView = Math.Clamp(c.Float("FieldOfView", 60), 1, 179);
        HideBody = FirstPerson && c.Bool("HideBody", true);
    }

    /// <summary>Игрок смотрит туда же, куда герой, пока не двинул мышь.</summary>
    private void Begin(in CharacterBody body, in Transform t)
    {
        if (started) return;
        (started, Yaw, Pitch) = (true, body.Facing(t), FirstPerson ? 0 : StartPitch);
    }

    /// <summary>virtualYaw — куда смотрит виртуальная камера, если снимает она.</summary>
    internal void Turn(InputActions input, float? virtualYaw, in CharacterBody body, in Transform t, float delta)
    {
        Begin(body, t);
        // мышь сообщает, на сколько сдвинулась, а стик — как сильно отклонён
        var look = input.Vector("Look") * LookSpeed * Angles.Degrees * (input.Now.Device == DeviceKind.Keyboard ? 1f : StickSpeed * delta);
        Yaw = virtualYaw ?? MathF.IEEERemainder(Yaw - look.X, MathF.Tau);
        Pitch = Math.Clamp(Pitch + look.Y, Math.Min(MinPitch, MaxPitch) * Angles.Degrees, MaxPitch * Angles.Degrees);
    }

    internal CameraPose Pose(IPhysics? physics, Entity entity, in CharacterBody body, in Transform t, float delta)
    {
        Begin(body, t);
        var rotation = Quaternion.CreateFromYawPitchRoll(Yaw, Pitch, 0);
        var eye = t.Position + Vector3.UnitY * (body.Feet + body.Height * LookHeight);
        if (FirstPerson) return new CameraPose(eye, rotation, FieldOfView);
        float room = Behind;
        var back = Vector3.Transform(Vector3.UnitZ, rotation);
        if (physics?.Sweep(entity, eye, back * room, CameraRadius) is { } wall) room *= wall.Fraction;
        // к стене камера прижимается сразу, а отъезжает плавно
        zoom = zoom <= 0 || room < zoom ? room : zoom + (room - zoom) * Angles.Part(delta, ZoomTime);
        return new CameraPose(eye + back * zoom, rotation, FieldOfView);
    }
}
