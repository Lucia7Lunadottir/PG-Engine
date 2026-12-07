using System.Numerics;

namespace PG.Core;

/// <summary>Положение объекта относительно родителя.</summary>
public readonly record struct Transform(Vector3 Position, Quaternion Rotation, Vector3 Scale)
{
    public static readonly Transform Identity = new(Vector3.Zero, Quaternion.Identity, Vector3.One);

    public static Transform Read(ComponentReader c)
    {
        var degrees = c.Vector("Rotation", Vector3.Zero) * (MathF.PI / 180f);
        // порядок как в редакторе (QQuaternion.fromEulerAngles): Z, затем X, затем Y
        var rotation = Quaternion.CreateFromYawPitchRoll(degrees.Y, degrees.X, degrees.Z);
        return new Transform(c.Vector("Position", Vector3.Zero), rotation, c.Vector("Scale", Vector3.One));
    }
}
