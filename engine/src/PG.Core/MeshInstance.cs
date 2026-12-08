using System.Numerics;

namespace PG;

/// <summary>Одна копия модели. Data — четыре твоих числа: в Shader Graph их читает нода InstanceData.</summary>
public struct MeshInstance(Vector3 position)
{
    public Vector3 Position = position;
    public Quaternion Rotation = Quaternion.Identity;
    public Vector3 Scale = Vector3.One;
    public Vector4 Data;
}
