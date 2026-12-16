using System.Numerics;

namespace PG.Import.Fbx;

/// <summary>
/// Положение узла FBX относительно родителя — по формуле самого формата:
/// T · Roff · Rp · Rpre · R · Rpost⁻¹ · Rp⁻¹ · Soff · Sp · S · Sp⁻¹. Повороты — углы Эйлера в градусах в порядке RotationOrder
/// (по умолчанию X, потом Y, потом Z). Geometric* — сдвиг только самой сетки, детей он не двигает.
/// System.Numerics: вектор-строка, поэтому порядок умножения обратный записи формулы.
/// </summary>
public static class FbxTransforms
{
    public static Matrix4x4 Local(FbxProperties p) => Local(p, null, null, null);

    /// <summary>То же, но сдвиг, поворот и масштаб — свои (кадр анимации); null — как в файле.</summary>
    public static Matrix4x4 Local(FbxProperties p, Vector3? translation, Vector3? rotation, Vector3? scaling)
    {
        var t = Matrix4x4.CreateTranslation(translation ?? p.Vector("Lcl Translation"));
        var roff = Matrix4x4.CreateTranslation(p.Vector("RotationOffset"));
        var rp = Matrix4x4.CreateTranslation(p.Vector("RotationPivot"));
        int order = (int)p.Number("RotationOrder");
        var pre = Euler(p.Vector("PreRotation"), 0);
        var r = Euler(rotation ?? p.Vector("Lcl Rotation"), order);
        var post = Euler(p.Vector("PostRotation"), 0);
        var soff = Matrix4x4.CreateTranslation(p.Vector("ScalingOffset"));
        var sp = Matrix4x4.CreateTranslation(p.Vector("ScalingPivot"));
        var s = Matrix4x4.CreateScale(scaling ?? p.Vector("Lcl Scaling", Vector3.One));
        Matrix4x4.Invert(post, out var postInverse);
        Matrix4x4.Invert(rp, out var rpInverse);
        Matrix4x4.Invert(sp, out var spInverse);
        // запись формулы справа налево: точка сначала умножается на Sp⁻¹, последним — на T
        return spInverse * s * sp * soff * rpInverse * postInverse * r * pre * rp * roff * t;
    }

    /// <summary>Сдвиг самой сетки (GeometricTranslation/Rotation/Scaling): T · R · S.</summary>
    public static Matrix4x4 Geometric(FbxProperties p) =>
        Matrix4x4.CreateScale(p.Vector("GeometricScaling", Vector3.One)) * Euler(p.Vector("GeometricRotation"), 0) * Matrix4x4.CreateTranslation(p.Vector("GeometricTranslation"));

    /// <summary>
    /// Поворот из углов в градусах. order — RotationOrder FBX: 0 XYZ, 1 XZY, 2 YZX, 3 YXZ, 4 ZXY, 5 ZYX — в каком порядке
    /// оси применяются к точке.
    /// </summary>
    public static Matrix4x4 Euler(Vector3 degrees, int order)
    {
        const float k = MathF.PI / 180;
        var (x, y, z) = (Matrix4x4.CreateRotationX(degrees.X * k), Matrix4x4.CreateRotationY(degrees.Y * k), Matrix4x4.CreateRotationZ(degrees.Z * k));
        return order switch
        {
            1 => x * z * y,
            2 => y * z * x,
            3 => y * x * z,
            4 => z * x * y,
            5 => z * y * x,
            _ => x * y * z,
        };
    }
}
