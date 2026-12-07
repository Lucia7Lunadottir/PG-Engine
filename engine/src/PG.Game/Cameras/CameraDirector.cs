using System.Numerics;

namespace PG.Cameras;

/// <summary>Место объекта в мире.</summary>
public readonly record struct Place(Vector3 Position, Quaternion Rotation);

/// <summary>
/// Выбирает главную виртуальную камеру (с наибольшим Priority) и плавно переходит от одной к другой.
/// Ничего не знает о графике: места объектов спрашивает у <c>where</c>.
/// </summary>
public sealed class CameraDirector(Func<string, Place?> where)
{
    private readonly Dictionary<string, CameraPose> poses = [];
    private IReadOnlyList<VirtualCamera> cameras = [];
    private CameraPose output, from;
    private string? active;
    private float blend = 1, time;

    public void Use(IEnumerable<VirtualCamera> list)
    {
        cameras = list.ToList();
        foreach (var gone in poses.Keys.Except(cameras.Select(c => c.Id)).ToList()) poses.Remove(gone);
    }

    /// <summary>null, если виртуальных камер нет: тогда работает обычная. hero — камера героя, она спорит с ними по Priority.</summary>
    public CameraPose? Step(float delta, HeroCamera? hero = null)
    {
        time += delta;
        VirtualCamera? main = null;
        foreach (var camera in cameras)
        {
            if (where(camera.Id) is not { } home) continue;
            poses[camera.Id] = Move(camera, home, delta);
            if (main is null || camera.Priority > main.Priority) main = camera;
        }
        if (hero is { } h && (main is null || h.Priority >= main.Priority))
        {
            main = new VirtualCamera(HeroCamera.Id) { Priority = h.Priority, BlendTime = h.BlendTime };
            poses[main.Id] = h.Pose;
        }
        if (main is null)
        {
            active = null;
            return null;
        }
        if (active != main.Id)
        {
            from = output;
            blend = active is null || main.BlendTime <= 0 ? 1 : 0;      // самая первая камера включается сразу
            active = main.Id;
        }
        if (blend < 1) blend = Math.Min(1, blend + delta / main.BlendTime);
        var pose = poses[main.Id];
        output = blend < 1 ? CameraPose.Blend(from, pose, blend * blend * (3 - 2 * blend)) : pose;
        return main.Shake > 0 ? Shaken(output, main.Shake) : output;
    }

    private CameraPose Move(VirtualCamera camera, Place home, float delta)
    {
        bool known = poses.TryGetValue(camera.Id, out var old);
        // доля пути за кадр; не зависит от частоты кадров
        float step = !known || camera.Damping <= 0 ? 1 : 1 - MathF.Exp(-delta / camera.Damping);

        var position = home.Position;
        if (camera.Follow.Length > 0 && where(camera.Follow) is { } target)
            position = target.Position + (camera.TurnWithTarget ? Vector3.Transform(camera.Offset, Heading(target.Rotation)) : camera.Offset);
        if (known) position = Vector3.Lerp(old.Position, position, step);

        var rotation = home.Rotation;
        if (camera.LookAt.Length > 0 && where(camera.LookAt) is { } seen)
            rotation = Look(seen.Position + Vector3.UnitY * camera.LookHeight - position, known ? old.Rotation : home.Rotation);
        if (known) rotation = Quaternion.Slerp(old.Rotation, rotation, step);
        return new CameraPose(position, Quaternion.Normalize(rotation), camera.FieldOfView);
    }

    /// <summary>Только поворот вокруг вертикали: камера не кувыркается вместе с героем.</summary>
    private static Quaternion Heading(Quaternion rotation)
    {
        var forward = Vector3.Transform(-Vector3.UnitZ, rotation);
        return Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(-forward.X, -forward.Z));
    }

    private static Quaternion Look(Vector3 direction, Quaternion fallback)
    {
        if (direction.LengthSquared() < 1e-6f) return fallback;
        direction = Vector3.Normalize(direction);
        var up = MathF.Abs(direction.Y) > .999f ? -Vector3.UnitZ : Vector3.UnitY;
        var view = Matrix4x4.CreateLookAt(Vector3.Zero, direction, up);
        return Matrix4x4.Invert(view, out var world) ? Quaternion.CreateFromRotationMatrix(world) : fallback;
    }

    /// <summary>Дрожание: сумма волн, которые не попадают в такт друг другу.</summary>
    private CameraPose Shaken(CameraPose pose, float power)
    {
        float Wave(float speed, float shift) => MathF.Sin(time * speed + shift) * .6f + MathF.Sin(time * speed * 1.73f + shift * 2) * .4f;
        var shift = new Vector3(Wave(21, 0), Wave(24, 2), 0) * power * .1f;
        return pose with { Position = pose.Position + Vector3.Transform(shift, pose.Rotation) };
    }
}
