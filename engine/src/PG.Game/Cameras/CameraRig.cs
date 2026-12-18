using System.Numerics;
using static PG.Cameras.CameraMath;

namespace PG.Cameras;

/// <summary>Одна живая камера: её настройки и то, где она сейчас. Каждый кадр: место → взгляд → препятствия → дрожание.</summary>
internal sealed class CameraRig(CameraWorld world)
{
    private bool started;
    private Vector3 position, targetBefore, velocity;
    private Quaternion rotation;
    private float yaw, pitch = -15 * Degrees, idle, room = 1, time, dolly;
    private Quaternion assigned = Quaternion.Identity;

    public CameraPose Step(VirtualCamera c, Place home, float delta)
    {
        time += delta;
        var follow = world.Target(c.Follow);
        var seen = world.Target(c.LookAt) ?? (c.LookAt.Length == 0 && NeedsAim(c) ? follow : null);
        if (!started) Begin(home, follow);
        TrackVelocity(seen ?? follow, delta);
        Steer(c, follow, delta);
        var wanted = Place(c, home, follow, delta);
        position = wanted;
        var before = rotation;
        if (started && c.Rotation == RotationControl.RotationComposer && c.Position == PositionControl.OrbitalFollow)
            CarryAim();
        rotation = Aim(c, home, follow, seen, delta);
        if (c.Position == PositionControl.PositionComposer && follow is { } framed)
        {
            if (started) position = Swing(Ahead(c, framed.Position + c.LookOffset), before);
            position = Frame(c, framed, delta);
        }
        (aimedYaw, aimedPitch) = (yaw, pitch);
        started = true;
        var eye = Confined(c, Unblocked(c, seen ?? follow, delta));
        return Finish(c, eye, seen ?? follow, delta);
    }

    private float aimedYaw, aimedPitch;

    /// <summary>Игрок повернул камеру: она едет вокруг цели по кругу. Запаздывает только за самой целью.</summary>
    private Vector3 Swing(Vector3 target, Quaternion before) =>
        target + Vector3.Transform(position - target, Quaternion.Normalize(rotation * Quaternion.Inverse(before)));

    /// <summary>Орбита повернулась — взгляд поворачивается вместе с ней, а не догоняет.</summary>
    private void CarryAim() =>
        rotation = YawPitch(YawOf(rotation) + yaw - aimedYaw, Math.Clamp(PitchOf(rotation) + pitch - aimedPitch, -1.55f, 1.55f));

    /// <summary>LookAt пуст — смотрим на ту же цель. Кроме PositionComposer: она ездит, а не поворачивается.</summary>
    private static bool NeedsAim(VirtualCamera c) => c.Position is not PositionControl.PositionComposer;

    private void Begin(Place home, Place? follow)
    {
        (position, rotation) = (home.Position, home.Rotation);
        assigned = follow?.Rotation ?? Quaternion.Identity;
        yaw = YawOf(follow?.Rotation ?? home.Rotation);
        if (follow is null) pitch = PitchOf(home.Rotation);
        targetBefore = follow?.Position ?? home.Position;
    }

    private void TrackVelocity(Place? target, float delta)
    {
        if (target is not { } t || delta <= 0) return;
        velocity += ((t.Position - targetBefore) / delta - velocity) * Part(delta, .2f);
        targetBefore = t.Position;
    }

    /// <summary>Мышь и стик.</summary>
    private void Steer(VirtualCamera c, Place? follow, float delta)
    {
        if (!c.UsesInput) return;
        var look = world.Look * c.LookSpeed * Degrees;
        idle = look.LengthSquared() > 1e-8f ? 0 : idle + delta;
        yaw -= look.X;
        if (c.RecenterWait >= 0 && idle > c.RecenterWait && follow is { } f)
            yaw += Turn(yaw, YawOf(f.Rotation)) * Part(delta, c.RecenterTime / 3);
        pitch = Math.Clamp(pitch + look.Y, Math.Min(c.Tilt.X, c.Tilt.Y) * Degrees, Math.Max(c.Tilt.X, c.Tilt.Y) * Degrees);
    }

    // --- место ------------------------------------------------------------------------------
    private Vector3 Place(VirtualCamera c, Place home, Place? follow, float delta)
    {
        if (c.Position == PositionControl.SplineDolly) return Dolly(c, home, follow, delta);
        if (follow is not { } target) return home.Position;
        return c.Position switch
        {
            PositionControl.Follow => c.Binding == Binding.LazyFollow ? Lazy(c, target, delta) : Damped(c, target.Position, Frame(c, target), c.Offset, delta),
            PositionControl.OrbitalFollow => Damped(c, target.Position, Yaw(yaw), Orbit(c), delta),
            PositionControl.ThirdPersonFollow => Shoulder(c, target, delta),
            PositionControl.HardLock => target.Position,
            PositionControl.PositionComposer => started ? position : target.Position + Vector3.Transform(Vector3.UnitZ, home.Rotation) * c.Distance,
            _ => home.Position,
        };
    }

    private Quaternion Frame(VirtualCamera c, Place target) => c.Binding switch
    {
        Binding.LockToTarget => target.Rotation,
        Binding.LockToTargetNoRoll => Yaw(YawOf(target.Rotation)),
        Binding.LockToTargetOnAssign => Yaw(YawOf(assigned)),
        _ => Quaternion.Identity,
    };

    private Vector3 anchor;
    private Vector3 arm;

    /// <summary>Damping отдельно по осям: вбок, вверх, вдоль. Поворот вокруг цели не запаздывает.</summary>
    private Vector3 Damped(VirtualCamera c, Vector3 target, Quaternion frame, Vector3 offset, float delta)
    {
        if (!started) anchor = target;
        var way = Vector3.Transform(target - anchor, Quaternion.Inverse(frame));
        way *= new Vector3(Part(delta, c.Damping.X), Part(delta, c.Damping.Y), Part(delta, c.Damping.Z));
        anchor += Vector3.Transform(way, frame);
        arm = Vector3.Transform(offset, frame);
        return anchor + arm;
    }

    /// <summary>Камера тянется за целью, сохраняя свою сторону.</summary>
    private Vector3 Lazy(VirtualCamera c, Place target, float delta)
    {
        var flat = position - target.Position;
        flat.Y = 0;
        if (flat.LengthSquared() < 1e-4f) flat = Vector3.UnitZ;
        float distance = new Vector2(c.Offset.X, c.Offset.Z).Length();
        return Damped(c, target.Position, Quaternion.Identity, Vector3.Normalize(flat) * distance + Vector3.UnitY * c.Offset.Y, delta);
    }

    private Vector3 Orbit(VirtualCamera c)
    {
        if (c.Orbit == OrbitStyle.Sphere)
            return Vector3.Transform(Vector3.UnitZ * c.Radius, Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch));
        // наклон взгляда вниз — камера выше: три кольца соединены плавной кривой
        float t = Height(c);                                             // 0 — нижнее кольцо, 1 — верхнее
        var control = c.MiddleRing * 2 - (c.BottomRing + c.TopRing) / 2;
        var ring = c.BottomRing * ((1 - t) * (1 - t)) + control * (2 * t * (1 - t)) + c.TopRing * (t * t);
        return new Vector3(0, ring.X, Math.Max(.01f, ring.Y));
    }

    private Vector3 Shoulder(VirtualCamera c, Place target, float delta)
    {
        var side = c.Shoulder with { X = c.Shoulder.X * (c.CameraSide * 2 - 1) };
        var hand = Damped(c, target.Position, Yaw(yaw), side + Vector3.UnitY * c.VerticalArm, delta);
        return hand + Vector3.Transform(Vector3.UnitZ * c.Distance, YawPitch(yaw, pitch));
    }

    /// <summary>Едем по рельсам: точки — дети объекта Spline.</summary>
    private Vector3 Dolly(VirtualCamera c, Place home, Place? follow, float delta)
    {
        var points = world.Children(c.Spline).Select(world.Where).OfType<Place>().Select(p => p.Position).ToArray();
        if (world.IsClosed(c.Spline) && points.Length > 2) points = [.. points, points[0]];
        if (points.Length == 0) return home.Position;
        float goal = c.AutoDolly && follow is { } target ? Rail.Nearest(points, target.Position) : c.SplinePosition;
        dolly = started ? dolly + (goal - dolly) * Part(delta, c.Damping.Z) : goal;
        return Rail.At(points, dolly);
    }

    /// <summary>Position Composer: камера не крутится, а ездит так, чтобы цель была в нужном месте экрана.</summary>
    private Vector3 Frame(VirtualCamera c, Place target, float delta)
    {
        var local = Vector3.Transform(Ahead(c, target.Position + c.LookOffset) - position, Quaternion.Inverse(rotation));
        float tall = 2 * c.Distance * MathF.Tan(c.FieldOfView * Degrees / 2);
        var size = new Vector2(tall * world.Aspect, tall);
        var off = new Vector2(local.X, local.Y) - c.Screen * size;
        var slack = c.DeadZone * size / 2;
        var move = new Vector3(Beyond(off.X, slack.X), Beyond(off.Y, slack.Y), local.Z + c.Distance);
        if (started)
            move *= new Vector3(Part(delta, c.Damping.X), Part(delta, c.Damping.Y), Part(delta, c.Damping.Z));
        return position + Vector3.Transform(move, rotation);
    }

    // --- взгляд ---------------------------------------------------------------------------------
    private Quaternion Aim(VirtualCamera c, Place home, Place? follow, Place? seen, float delta)
    {
        switch (c.Rotation)
        {
            case RotationControl.HardLookAt when seen is { } t:
                return Look(t.Position + c.LookOffset - position, rotation);
            case RotationControl.RotationComposer when seen is { } t:
                return Compose(c, Ahead(c, t.Position + c.LookOffset), delta);
            case RotationControl.PanTilt:
                return YawPitch(yaw, pitch);
            case RotationControl.SameAsTarget when follow is { } f:
                return started ? Quaternion.Slerp(rotation, f.Rotation, Part(delta, c.AimDamping)) : f.Rotation;
        }
        if (c.Position == PositionControl.ThirdPersonFollow && follow is not null)
            return YawPitch(yaw, pitch);
        return home.Rotation;
    }

    /// <summary>
    /// Rotation Composer. Внутри мёртвой зоны камера не шевелится; в мягкой — плавно доворачивает; за её край цель не выпускает.
    /// </summary>
    private Quaternion Compose(VirtualCamera c, Vector3 target, float delta)
    {
        var way = target - position;
        if (way.LengthSquared() < 1e-6f) return rotation;
        float halfY = c.FieldOfView * Degrees / 2, halfX = MathF.Atan(MathF.Tan(halfY) * world.Aspect);
        // чтобы цель оказалась в точке Screen, смотреть надо чуть мимо неё
        float aimX = MathF.Atan(c.Screen.X * 2 * MathF.Tan(halfX)), aimY = MathF.Atan(c.Screen.Y * 2 * MathF.Tan(halfY));
        float wantYaw = MathF.Atan2(-way.X, -way.Z) + aimX, wantPitch = MathF.Asin(Math.Clamp(way.Y / way.Length(), -1, 1)) - aimY;
        if (!started) return YawPitch(wantYaw, wantPitch);
        float nowYaw = YawOf(rotation), nowPitch = PitchOf(rotation);
        float part = Part(delta, c.AimDamping);
        nowYaw += Shift(Turn(nowYaw, wantYaw), c.DeadZone.X * halfX, c.SoftZone.X * halfX, part);
        nowPitch += Shift(wantPitch - nowPitch, c.DeadZone.Y * halfY, c.SoftZone.Y * halfY, part);
        return YawPitch(nowYaw, Math.Clamp(nowPitch, -1.55f, 1.55f));
    }

    private static float Shift(float off, float dead, float soft, float part)
    {
        float turn = Beyond(off, dead) * part;
        soft = Math.Max(soft, dead);
        return MathF.Abs(off - turn) > soft ? off - MathF.Sign(off) * soft : turn;
    }

    private static float Beyond(float value, float slack) => MathF.Abs(value) <= slack ? 0 : value - MathF.Sign(value) * slack;

    /// <summary>Смотреть чуть вперёд по ходу цели.</summary>
    private Vector3 Ahead(VirtualCamera c, Vector3 target) => target + velocity with { Y = 0 } * c.Lookahead;

    // --- препятствия, объектив -------------------------------------------------------------------------
    private Vector3 Unblocked(VirtualCamera c, Place? target, float delta)
    {
        if (!c.AvoidObstacles || target is not { } t) return position;
        var from = t.Position + c.LookOffset;
        var way = position - from;
        if (way.LengthSquared() < 1e-4f) return position;
        float free = world.Sweep(from, c.Follow.Length > 0 ? c.Follow : c.LookAt, way, c.ObstacleRadius);
        room = free < room ? free : room + (free - room) * Part(delta, .25f);      // к стене сразу, обратно плавно
        return from + way * room;
    }

    private Vector3 Confined(VirtualCamera c, Vector3 eye)
    {
        if (world.Where(c.ConfineTo) is not { } box || world.Size(c.ConfineTo) is not { } size) return eye;
        var local = Vector3.Transform(eye - box.Position, Quaternion.Inverse(box.Rotation));
        var half = size / 2;
        if (c.ConfineScreen)
        {
            // весь кадр внутри коробки: край экрана на глубине цели (2D — плоскость уровня) не выходит за её стенки
            var seen = world.Target(c.Follow.Length > 0 ? c.Follow : c.LookAt);
            float depth = seen is { } target ? MathF.Abs(Vector3.Dot(target.Position - eye, Vector3.Transform(-Vector3.UnitZ, rotation))) : c.Distance;
            float tall = depth * MathF.Tan(c.FieldOfView * Degrees / 2);
            var frame = new Vector3(tall * world.Aspect, tall, 0);
            var room = Vector3.Max(Vector3.Zero, half - frame);
            local = Vector3.Clamp(local, -room, room) with { Z = Math.Clamp(local.Z, -half.Z, half.Z) };
            return box.Position + Vector3.Transform(local, box.Rotation);
        }
        return box.Position + Vector3.Transform(Vector3.Clamp(local, -half, half), box.Rotation);
    }

    /// <summary>Где камера на орбите по высоте: 0 — внизу, 1 — наверху (наклон взгляда в пределах Tilt).</summary>
    private float Height(VirtualCamera c)
    {
        float low = Math.Min(c.Tilt.X, c.Tilt.Y) * Degrees, high = Math.Max(c.Tilt.X, c.Tilt.Y) * Degrees;
        return high > low ? Math.Clamp((high - pitch) / (high - low), 0, 1) : .5f;
    }

    /// <summary>Модификатор орбиты: посередине — обычное значение, к верху и к низу — своё.</summary>
    private static float ByHeight(float middle, float top, float bottom, float height) =>
        height >= .5f ? middle + (top - middle) * (height - .5f) * 2 : bottom + (middle - bottom) * height * 2;

    private float groupRadius;

    /// <summary>Группа расходится — камера отъезжает или шире открывает объектив.</summary>
    private void FrameGroup(VirtualCamera c, ref Vector3 eye, ref float lens, float delta)
    {
        var group = world.Groups.Contains(c.LookAt) ? c.LookAt : c.Follow;
        if (c.Framing == GroupFraming.None || !world.Groups.Contains(group) || world.Target(group) is not { } middle)
            return;
        float radius = world.GroupRadius(group);
        groupRadius = groupRadius <= 0 ? radius : groupRadius + (radius - groupRadius) * Part(delta, .4f);
        var way = eye - middle.Position;
        float distance = Math.Max(.1f, way.Length()), fit = groupRadius / c.FramingSize / Math.Min(1, world.Aspect);
        if (c.Framing == GroupFraming.Zoom)
            lens = Math.Clamp(2 * MathF.Atan(fit / distance) / Degrees, 5, 120);
        else eye = middle.Position + way / distance * Math.Max(.5f, fit / MathF.Tan(lens * Degrees / 2));
    }

    private CameraPose Finish(VirtualCamera c, Vector3 eye, Place? target, float delta)
    {
        float lens = c.FieldOfView, shaking = c.NoiseAmplitude;
        if (c.ModifyByHeight)
        {
            float height = Height(c);
            lens = ByHeight(lens, c.HeightFieldOfView.X, c.HeightFieldOfView.Y, height);
            shaking *= ByHeight(1, c.HeightNoise.X, c.HeightNoise.Y, height);
        }
        FrameGroup(c, ref eye, ref lens, delta);
        if (c.FollowZoom && target is { } t)
            lens = Math.Clamp(2 * MathF.Atan(c.ZoomWidth / world.Aspect / 2 / Math.Max(.1f, (t.Position - eye).Length())) / Degrees, 3, 120);
        var turned = rotation * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -c.Dutch * Degrees);
        var (shift, shake) = CameraNoise.At(c.Noise, time * c.NoiseFrequency, shaking);
        turned = Quaternion.Normalize(turned * shake);
        return new CameraPose(eye + Vector3.Transform(shift, turned), turned, lens);
    }
}

/// <summary>Рельсы через точки (кривая Катмулла — Рома).</summary>
internal static class Rail
{
    private const int Samples = 24;

    /// <summary>part — от 0 (первая точка) до 1 (последняя).</summary>
    public static Vector3 At(Vector3[] points, float part)
    {
        if (points.Length == 1) return points[0];
        float at = Math.Clamp(part, 0, 1) * (points.Length - 1);
        int i = Math.Min((int)at, points.Length - 2);
        float t = at - i;
        Vector3 a = points[Math.Max(0, i - 1)], b = points[i], c = points[i + 1], d = points[Math.Min(points.Length - 1, i + 2)];
        return .5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * (t * t) + (3 * b - a - 3 * c + d) * (t * t * t));
    }

    public static float Nearest(Vector3[] points, Vector3 target)
    {
        int count = Math.Max(1, (points.Length - 1) * Samples);
        return Enumerable.Range(0, count + 1).Select(i => (float)i / count).MinBy(part => Vector3.DistanceSquared(At(points, part), target));
    }
}

/// <summary>Дрожание камеры: плавный шум, разный для каждой оси.</summary>
internal static class CameraNoise
{
    // вид -> (сдвиг в метрах, поворот в градусах, быстрота)
    private static (float Move, float Turn, float Speed) Profile(NoiseKind kind) => kind switch
    {
        NoiseKind.Handheld => (.02f, .6f, .5f),
        NoiseKind.HandheldStrong => (.06f, 2f, .9f),
        NoiseKind.Shake => (.12f, 2.5f, 12f),
        NoiseKind.Earthquake => (.25f, 3f, 5f),
        _ => default,
    };

    public static (Vector3 Shift, Quaternion Turn) At(NoiseKind kind, float time, float power)
    {
        if (kind == NoiseKind.None || power <= 0) return (Vector3.Zero, Quaternion.Identity);
        var (move, turn, speed) = Profile(kind);
        float t = time * speed;
        var shift = new Vector3(Smooth(t, 11), Smooth(t, 47), Smooth(t, 83)) * move * power;
        var angles = new Vector3(Smooth(t, 131), Smooth(t, 173), Smooth(t, 211)) * turn * power * CameraMath.Degrees;
        return (shift, Quaternion.CreateFromYawPitchRoll(angles.Y, angles.X, angles.Z * .5f));
    }

    /// <summary>От −1 до 1: два слоя шума.</summary>
    private static float Smooth(float t, int seed) => Wave(t, seed) * .7f + Wave(t * 2.13f, seed + 7) * .3f;

    private static float Wave(float t, int seed)
    {
        int i = (int)MathF.Floor(t);
        float f = t - i;
        f = f * f * (3 - 2 * f);
        return Hash(i, seed) + (Hash(i + 1, seed) - Hash(i, seed)) * f;
    }

    private static float Hash(int n, int seed)
    {
        uint h = (uint)(n * 374761393 + seed * 668265263);
        h = (h ^ h >> 13) * 1274126177;
        return ((h ^ h >> 16) & 0xffff) / 32767.5f - 1;
    }
}
