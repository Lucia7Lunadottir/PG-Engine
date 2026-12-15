namespace PG.Import;

/// <summary>
/// Повороты так же, как их считал редактор на Python (QQuaternion из Qt: числа одинарной точности, углы Эйлера в градусах,
/// порядок Z, потом X, потом Y). Нужно, чтобы перенесённая сцена получала те же углы до пятого знака, что и раньше.
/// </summary>
public readonly record struct Turn(float W, float X, float Y, float Z)
{
    public static readonly Turn None = new(1, 0, 0, 0);

    /// <summary>Поворот на angle градусов вокруг оси (x, y, z).</summary>
    public static Turn AroundAxis(float x, float y, float z, float angle)
    {
        float length = MathF.Sqrt(x * x + y * y + z * z);
        if (length > 0 && MathF.Abs(length - 1) > 1e-5f) (x, y, z) = (x / length, y / length, z / length);
        float a = angle / 2 * (MathF.PI / 180), s = MathF.Sin(a), c = MathF.Cos(a);
        return new Turn(c, x * s, y * s, z * s).Normalized();
    }

    public Turn Normalized()
    {
        double length = Math.Sqrt((double)W * W + (double)X * X + (double)Y * Y + (double)Z * Z);
        if (Math.Abs(length - 1) < 1e-5 || length == 0) return this;
        return new Turn((float)(W / length), (float)(X / length), (float)(Y / length), (float)(Z / length));
    }

    public static Turn operator *(Turn q1, Turn q2)
    {
        float yy = (q1.W - q1.Y) * (q2.W + q2.Z), zz = (q1.W + q1.Y) * (q2.W - q2.Z), ww = (q1.Z + q1.X) * (q2.X + q2.Y);
        float xx = ww + yy + zz, qq = .5f * (xx + (q1.Z - q1.X) * (q2.X - q2.Y));
        float w = qq - ww + (q1.Z - q1.Y) * (q2.Y - q2.Z);
        float x = qq - xx + (q1.X + q1.W) * (q2.X + q2.W);
        float y = qq - yy + (q1.W - q1.X) * (q2.Y + q2.Z);
        float z = qq - zz + (q1.Z + q1.Y) * (q2.W - q2.X);
        return new Turn(w, x, y, z);
    }

    /// <summary>Из углов Эйлера в градусах (как QQuaternion.fromEulerAngles).</summary>
    public static Turn FromEuler(float pitch, float yaw, float roll)
    {
        const float half = MathF.PI / 360;
        (pitch, yaw, roll) = (pitch * half, yaw * half, roll * half);
        float c1 = MathF.Cos(yaw), s1 = MathF.Sin(yaw), c2 = MathF.Cos(roll), s2 = MathF.Sin(roll), c3 = MathF.Cos(pitch), s3 = MathF.Sin(pitch);
        float c1c2 = c1 * c2, s1s2 = s1 * s2;
        return new Turn(c1c2 * c3 + s1s2 * s3, c1c2 * s3 + s1s2 * c3, s1 * c2 * c3 - c1 * s2 * s3, c1 * s2 * c3 - s1 * c2 * s3);
    }

    /// <summary>Углы Эйлера в градусах [x, y, z] (как QQuaternion.toEulerAngles: считается в двойной точности).</summary>
    public float[] Euler()
    {
        double x = X, y = Y, z = Z, w = W;
        double xx = x * x, xy = x * y, xz = x * z, xw = x * w, yy = y * y, yz = y * z, yw = y * w, zz = z * z, zw = z * w;
        double lengthSquared = xx + yy + zz + w * w;
        if (Math.Abs(lengthSquared - 1) > 1e-12 && Math.Abs(lengthSquared) > 1e-12)
        {
            xx /= lengthSquared; xy /= lengthSquared; xz /= lengthSquared; xw /= lengthSquared; yy /= lengthSquared;
            yz /= lengthSquared; yw /= lengthSquared; zz /= lengthSquared; zw /= lengthSquared;
        }
        double pitch, yaw, roll;
        // как Qt: поворот «ровно вверх или вниз» узнаётся в одинарной точности — тогда roll = 0, а не два больших угла
        float xf = X, yf = Y, zf = Z, wf = W, lf = xf * xf + yf * yf + zf * zf + wf * wf;
        float sinf = -2f * (yf * zf / (MathF.Abs(lf - 1) > 1e-5f ? lf : 1) - xf * wf / (MathF.Abs(lf - 1) > 1e-5f ? lf : 1));
        if (MathF.Abs(sinf) >= 1)
        {
            float yyf = yf * yf, zzf = zf * zf, xyf = xf * yf, zwf = zf * wf;
            if (MathF.Abs(lf - 1) > 1e-5f) (yyf, zzf, xyf, zwf) = (yyf / lf, zzf / lf, xyf / lf, zwf / lf);
            float yawf = MathF.Atan2(-2f * (xyf - zwf), 1f - 2f * (yyf + zzf)) * (sinf > 0 ? -1 : 1);
            return [MathF.CopySign(90f, sinf), yawf * (180 / MathF.PI), 0];
        }
        double sinp = -2 * (yz - xw);
        pitch = Math.Abs(sinp) >= 1 ? Math.CopySign(Math.PI / 2, sinp) : Math.Asin(sinp);
        if (pitch < Math.PI / 2 && pitch > -Math.PI / 2)
        {
            yaw = Math.Atan2(2 * (xz + yw), 1 - 2 * (xx + yy));
            roll = Math.Atan2(2 * (xy + zw), 1 - 2 * (xx + zz));
        }
        else
        {
            roll = 0;
            yaw = (pitch > 0 ? 1 : -1) * Math.Atan2(-2 * (xy - zw), 1 - 2 * (yy + zz));
        }
        const double degrees = 180 / Math.PI;
        return [(float)(pitch * degrees), (float)(yaw * degrees), (float)(roll * degrees)];
    }

    /// <summary>Повернуть вектор (как QQuaternion.rotatedVector).</summary>
    public (float X, float Y, float Z) Rotate(float x, float y, float z)
    {
        var r = this * new Turn(0, x, y, z) * new Turn(W, -X, -Y, -Z);
        return (r.X, r.Y, r.Z);
    }

    /// <summary>[x, y, z] округлённые до 5 знаков — так их пишет в сцену редактор (transforms.numbers).</summary>
    public static double[] Rounded(params float[] v) => [.. v.Select(n => Math.Round((double)n, 5, MidpointRounding.ToEven))];
}
