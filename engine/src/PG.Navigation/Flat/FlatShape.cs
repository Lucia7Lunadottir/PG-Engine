using System.Numerics;

namespace PG.Navigation.Flat;

/// <summary>Твёрдое на плоскости 2D-навигации (XY): из него сетка узнаёт, где стены и пол.</summary>
public abstract class FlatShape
{
    public abstract Vector2 Low { get; }

    public abstract Vector2 High { get; }

    public abstract bool Contains(Vector2 point);
}

/// <summary>
/// Коробка, как её видно в плоскости XY на глубине sliceZ: коробку 2D режут по её же глубине,
/// коробку 3D — по плоскости игры (там, где её пересекает плоскость Z = 0).
/// </summary>
public sealed class FlatBox : FlatShape
{
    private readonly Vector3 center, half;
    private readonly Quaternion inverse;
    private readonly float sliceZ;

    public FlatBox(Vector3 center, Quaternion rotation, Vector3 half, float sliceZ)
    {
        (this.center, this.half, this.sliceZ) = (center, Vector3.Abs(half), sliceZ);
        inverse = Quaternion.Inverse(rotation);
        var low = new Vector2(float.MaxValue);
        var high = new Vector2(float.MinValue);
        for (int corner = 0; corner < 8; corner++)
        {
            var local = new Vector3((corner & 1) == 0 ? -half.X : half.X, (corner & 2) == 0 ? -half.Y : half.Y, (corner & 4) == 0 ? -half.Z : half.Z);
            var world = center + Vector3.Transform(local, rotation);
            low = Vector2.Min(low, new Vector2(world.X, world.Y));
            high = Vector2.Max(high, new Vector2(world.X, world.Y));
        }
        (Low, High) = (low, high);
    }

    public override Vector2 Low { get; }

    public override Vector2 High { get; }

    public override bool Contains(Vector2 point)
    {
        var local = Vector3.Transform(new Vector3(point, sliceZ) - center, inverse);
        return MathF.Abs(local.X) <= half.X && MathF.Abs(local.Y) <= half.Y && MathF.Abs(local.Z) <= half.Z;
    }
}

public sealed class FlatCircle(Vector2 center, float radius) : FlatShape
{
    public override Vector2 Low => center - new Vector2(radius);

    public override Vector2 High => center + new Vector2(radius);

    public override bool Contains(Vector2 point) => Vector2.DistanceSquared(point, center) <= radius * radius;
}

/// <summary>Капсула: отрезок от start до end, раздутый на radius.</summary>
public sealed class FlatCapsule(Vector2 start, Vector2 end, float radius) : FlatShape
{
    public override Vector2 Low => Vector2.Min(start, end) - new Vector2(radius);

    public override Vector2 High => Vector2.Max(start, end) + new Vector2(radius);

    public override bool Contains(Vector2 point)
    {
        var line = end - start;
        float length = line.LengthSquared();
        float along = length <= 0 ? 0 : Math.Clamp(Vector2.Dot(point - start, line) / length, 0, 1);
        return Vector2.DistanceSquared(point, start + line * along) <= radius * radius;
    }
}
