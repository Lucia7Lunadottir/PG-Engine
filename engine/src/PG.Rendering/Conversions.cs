using Stride.Core.Mathematics;

namespace PG.Rendering;

/// <summary>Переход от типов PG.Core к типам Stride.</summary>
internal static class Conversions
{
    public static Vector3 ToStride(this System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);
    public static Quaternion ToStride(this System.Numerics.Quaternion q) => new(q.X, q.Y, q.Z, q.W);
    public static Color3 ToColor(this System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);
}
