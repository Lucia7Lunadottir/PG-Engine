using System.Numerics;

namespace PG;

/// <summary>Где стоит объект, как повёрнут и какого размера (относительно родителя).</summary>
[AddComponentMenu]
public struct Transform : IComponent
{
    public Vector3 Position;
    [Kind("vec3")]
    public Quaternion Rotation;
    [Default(1f, 1f, 1f)]
    public Vector3 Scale;

    /// <summary>Куда объект смотрит.</summary>
    public readonly Vector3 Forward => Vector3.Transform(-Vector3.UnitZ, Rotation);

    public readonly Matrix4x4 Matrix => Matrix4x4.CreateScale(Scale) * Matrix4x4.CreateFromQuaternion(Rotation) * Matrix4x4.CreateTranslation(Position);

    /// <summary>Вправо и вверх от объекта.</summary>
    public readonly Vector3 Right => Vector3.Transform(Vector3.UnitX, Rotation);

    public readonly Vector3 Up => Vector3.Transform(Vector3.UnitY, Rotation);

    /// <summary>Поворот в градусах, как в «Свойствах».</summary>
    public Vector3 EulerAngles
    {
        readonly get => Rotation.eulerAngles;
        set => Rotation = Quaternion.Euler(value);
    }

    /// <summary>Повернуться к точке. up — где верх; обычно вертикаль.</summary>
    public void LookAt(Vector3 target) => LookAt(target, Vector3.UnitY);

    public void LookAt(Vector3 target, Vector3 up)
    {
        if ((target - Position).LengthSquared() > 1e-12f)
            Rotation = Quaternion.LookRotation(target - Position, up);
    }

    /// <summary>Повернуть на столько градусов вокруг своих осей.</summary>
    public void Rotate(Vector3 degrees) => Rotation = Quaternion.Normalize(Rotation * Quaternion.Euler(degrees));

    public void Rotate(float x, float y, float z) => Rotate(new Vector3(x, y, z));

    /// <summary>Сдвинуться: по умолчанию вдоль своих осей (<c>Translate(Vector3.forward * speed * time.Delta)</c>), world — по осям мира.</summary>
    public void Translate(Vector3 by, bool world = false) => Position += world ? by : Vector3.Transform(by, Rotation);

    /// <summary>Точку из своих осей — в оси родителя.</summary>
    public readonly Vector3 TransformPoint(Vector3 local) => Vector3.Transform(local, Matrix);

    /// <summary>Повернуть вокруг вертикали, в градусах.</summary>
    public void Turn(float degrees) =>
        Rotation = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitY, degrees * (MathF.PI / 180f)) * Rotation);
}
