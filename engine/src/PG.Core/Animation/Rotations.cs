using System.Numerics;

namespace PG.Core.Animation;

public static class Rotations
{
    /// <summary>Поворот от одного направления к другому.</summary>
    public static Quaternion Between(Vector3 from, Vector3 to)
    {
        if (from.LengthSquared() < 1e-10f || to.LengthSquared() < 1e-10f) return Quaternion.Identity;
        (from, to) = (Vector3.Normalize(from), Vector3.Normalize(to));
        float dot = Vector3.Dot(from, to);
        if (dot > .9999999f) return Quaternion.Identity;
        var axis = dot < -.9999f ? Vector3.Cross(from, MathF.Abs(from.Y) < .9f ? Vector3.UnitY : Vector3.UnitX) : Vector3.Cross(from, to);
        return Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.Atan2(Vector3.Cross(from, to).Length(), dot));
    }

    /// <summary>Тот же поворот, но короткой дорогой.</summary>
    public static Quaternion Shortest(Quaternion q) => q.W < 0 ? -q : q;
}
