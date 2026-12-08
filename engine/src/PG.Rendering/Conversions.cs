using Stride.Core.Mathematics;

namespace PG.Rendering;

/// <summary>Переход от типов PG.Core к типам Stride.</summary>
public static class Conversions
{
    public static Vector3 ToStride(this System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);
    public static System.Numerics.Vector3 ToNumerics(this Vector3 v) => new(v.X, v.Y, v.Z);
    public static System.Numerics.Matrix4x4 ToNumerics(this Matrix m) => new(m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24, m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44);
    public static Quaternion ToStride(this System.Numerics.Quaternion q) => new(q.X, q.Y, q.Z, q.W);
    public static Color3 ToColor(this System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);
}
