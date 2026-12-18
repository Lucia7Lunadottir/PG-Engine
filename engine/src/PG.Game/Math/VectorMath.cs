using System.Numerics;

namespace PG;

/// <summary>
/// Привычные удобства для Vector3 и Quaternion: <c>Vector3.up</c>, <c>v.normalized</c>, <c>Quaternion.Euler(0, 90, 0)</c>, <c>Quaternion.LookRotation(dir)</c>.
/// Углы в градусах и в том же порядке, что в «Свойствах»: Euler(x, y, z) — ровно тот поворот, который там покажут эти числа.
/// Вперёд у нас — минус Z (Transform.Forward), поэтому <c>Vector3.forward</c> = (0, 0, -1).
/// </summary>
public static class VectorMath
{
    private const float Deg = 180 / MathF.PI, Rad = MathF.PI / 180;

    extension(Vector3)
    {
        public static Vector3 zero => Vector3.Zero;
        public static Vector3 one => Vector3.One;
        public static Vector3 up => Vector3.UnitY;
        public static Vector3 down => -Vector3.UnitY;
        public static Vector3 right => Vector3.UnitX;
        public static Vector3 left => -Vector3.UnitX;

        /// <summary>Куда смотрит объект без поворота: (0, 0, -1).</summary>
        public static Vector3 forward => -Vector3.UnitZ;
        public static Vector3 back => Vector3.UnitZ;

        /// <summary>Угол между направлениями, в градусах, от 0 до 180.</summary>
        public static float Angle(Vector3 from, Vector3 to)
        {
            float lengths = MathF.Sqrt(from.LengthSquared() * to.LengthSquared());
            return lengths < 1e-15f ? 0 : MathF.Acos(Math.Clamp(Vector3.Dot(from, to) / lengths, -1, 1)) * Deg;
        }

        /// <summary>Угол со знаком: плюс — против часовой, если смотреть с конца axis.</summary>
        public static float SignedAngle(Vector3 from, Vector3 to, Vector3 axis) => Vector3.Angle(from, to) * MathF.Sign(Vector3.Dot(axis, Vector3.Cross(from, to)) is var s && s == 0 ? 1 : s);

        /// <summary>
        /// Точка, повёрнутая вокруг pivot: <c>Vector3.RotateAround(wolf, hero, Vector3.up, 90)</c> — на четверть круга вокруг героя.
        /// Плюс — по часовой стрелке, если смотреть с конца axis (сверху для Vector3.up), как RotateAround в Unity.
        /// </summary>
        public static Vector3 RotateAround(Vector3 point, Vector3 pivot, Vector3 axis, float degrees) =>
            pivot + Vector3.Transform(point - pivot, Turn(axis, degrees));

        /// <summary>Шагнуть от current к target не дальше maxDistance.</summary>
        public static Vector3 MoveTowards(Vector3 current, Vector3 target, float maxDistance)
        {
            var to = target - current;
            float far = to.Length();
            return far <= maxDistance || far < 1e-6f ? target : current + to / far * maxDistance;
        }

        public static Vector3 ClampMagnitude(Vector3 v, float most) => v.LengthSquared() > most * most ? Vector3.Normalize(v) * most : v;

        /// <summary>То, что остаётся от v на плоскости с этой нормалью.</summary>
        public static Vector3 ProjectOnPlane(Vector3 v, Vector3 normal) => normal.LengthSquared() < 1e-12f ? v : v - Vector3.Dot(v, normal) / normal.LengthSquared() * normal;

        public static Vector3 Project(Vector3 v, Vector3 onto) => onto.LengthSquared() < 1e-12f ? Vector3.Zero : Vector3.Dot(v, onto) / onto.LengthSquared() * onto;

        /// <summary>Плавно догнать target. velocity храни в поле компонента между кадрами.</summary>
        public static Vector3 SmoothDamp(Vector3 current, Vector3 target, ref Vector3 velocity, float smoothTime, float deltaTime)
        {
            var (x, y, z) = (velocity.X, velocity.Y, velocity.Z);
            var result = new Vector3(Mathf.SmoothDamp(current.X, target.X, ref x, smoothTime, deltaTime), Mathf.SmoothDamp(current.Y, target.Y, ref y, smoothTime, deltaTime), Mathf.SmoothDamp(current.Z, target.Z, ref z, smoothTime, deltaTime));
            velocity = new Vector3(x, y, z);
            return result;
        }
    }

    extension(Vector3 v)
    {
        public float magnitude => v.Length();
        public float sqrMagnitude => v.LengthSquared();

        /// <summary>Длиной 1; у нулевого — ноль, а не NaN.</summary>
        public Vector3 normalized => v.LengthSquared() < 1e-12f ? Vector3.Zero : Vector3.Normalize(v);
    }

    extension(Quaternion)
    {
        public static Quaternion identity => Quaternion.Identity;

        /// <summary>Поворот из градусов, как в «Свойствах»: сначала вокруг Z, затем X, затем Y.</summary>
        public static Quaternion Euler(float x, float y, float z) => Quaternion.CreateFromYawPitchRoll(y * Rad, x * Rad, z * Rad);

        public static Quaternion Euler(Vector3 degrees) => Quaternion.Euler(degrees.X, degrees.Y, degrees.Z);

        public static Quaternion AngleAxis(float degrees, Vector3 axis) => Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), degrees * Rad);

        /// <summary>Поворот, после которого объект смотрит туда (его Forward = forward).</summary>
        public static Quaternion LookRotation(Vector3 forward) => Quaternion.LookRotation(forward, Vector3.UnitY);

        public static Quaternion LookRotation(Vector3 forward, Vector3 up)
        {
            if (forward.LengthSquared() < 1e-12f) return Quaternion.Identity;
            var back = -Vector3.Normalize(forward);
            var side = Vector3.Cross(up, back);
            if (side.LengthSquared() < 1e-12f)
                side = Vector3.Cross(MathF.Abs(back.Y) < .9f ? Vector3.UnitY : Vector3.UnitX, back);
            side = Vector3.Normalize(side);
            var top = Vector3.Cross(back, side);
            var m = new Matrix4x4(side.X, side.Y, side.Z, 0, top.X, top.Y, top.Z, 0, back.X, back.Y, back.Z, 0, 0, 0, 0, 1);
            return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(m));
        }

        /// <summary>Угол между поворотами, в градусах.</summary>
        public static float Angle(Quaternion a, Quaternion b) => MathF.Acos(Math.Min(MathF.Abs(Quaternion.Dot(Quaternion.Normalize(a), Quaternion.Normalize(b))), 1)) * 2 * Deg;

        /// <summary>Повернуть от from к to не больше чем на maxDegrees.</summary>
        public static Quaternion RotateTowards(Quaternion from, Quaternion to, float maxDegrees)
        {
            float angle = Quaternion.Angle(from, to);
            return angle < 1e-4f ? to : Quaternion.Slerp(from, to, Math.Min(1, maxDegrees / angle));
        }

        public static Quaternion FromToRotation(Vector3 from, Vector3 to)
        {
            var (a, b) = (Vector3.Normalize(from), Vector3.Normalize(to));
            float dot = Vector3.Dot(a, b);
            if (dot > .999999f) return Quaternion.Identity;
            if (dot < -.999999f)
            {
                var axis = Vector3.Cross(Vector3.UnitX, a);
                if (axis.LengthSquared() < 1e-6f) axis = Vector3.Cross(Vector3.UnitY, a);
                return Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.PI);
            }
            return Quaternion.Normalize(new Quaternion(Vector3.Cross(a, b), 1 + dot));
        }
    }

    extension(Quaternion q)
    {
        /// <summary>Те же три угла, что покажут «Свойства».</summary>
        public Vector3 eulerAngles
        {
            get
            {
                var n = Quaternion.Normalize(q);
                float xx = n.X * n.X, yy = n.Y * n.Y, zz = n.Z * n.Z, xy = n.X * n.Y, xz = n.X * n.Z, yz = n.Y * n.Z, wx = n.W * n.X, wy = n.W * n.Y, wz = n.W * n.Z;
                float sin = -2 * (yz - wx);
                float pitch = MathF.Abs(sin) >= 1 ? MathF.CopySign(MathF.PI / 2, sin) : MathF.Asin(sin);
                float yaw = MathF.Atan2(2 * (xz + wy), 1 - 2 * (xx + yy)), roll = MathF.Atan2(2 * (xy + wz), 1 - 2 * (xx + zz));
                return new Vector3(pitch, yaw, roll) * Deg;
            }
        }
    }

    /// <summary>Поворот вокруг axis на degrees: плюс — по часовой стрелке, если смотреть с конца оси (как в Unity).</summary>
    public static Quaternion Turn(Vector3 axis, float degrees) =>
        axis.LengthSquared() < 1e-12f ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), -degrees * Rad);
}
