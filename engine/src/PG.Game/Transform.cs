using System.Numerics;

namespace PG;

/// <summary>Где стоит объект, как повёрнут и какого размера (относительно родителя).</summary>
public struct Transform : IComponent
{
    public Vector3 Position;
    public Quaternion Rotation;
    public Vector3 Scale;

    /// <summary>Куда объект смотрит.</summary>
    public readonly Vector3 Forward => Vector3.Transform(-Vector3.UnitZ, Rotation);

    public readonly Matrix4x4 Matrix => Matrix4x4.CreateScale(Scale) * Matrix4x4.CreateFromQuaternion(Rotation) * Matrix4x4.CreateTranslation(Position);

    /// <summary>Повернуть вокруг вертикали, в градусах.</summary>
    public void Turn(float degrees) =>
        Rotation = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitY, degrees * (MathF.PI / 180f)) * Rotation);
}
