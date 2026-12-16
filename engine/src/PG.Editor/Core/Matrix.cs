using PG.Core;

namespace PG.Editor.Core;

/// <summary>
/// Матрица 4 × 4 в одинарной точности, по столбцам, с теми же действиями, что QMatrix4x4 у Python-редактора:
/// translate, rotate, scale умножают справа; map — точка, mapVector — направление.
/// </summary>
public readonly struct Matrix : IEquatable<Matrix>
{
    private readonly float[] m;             // m[column * 4 + row], как у Qt

    private Matrix(float[] values) => m = values;

    public static Matrix Identity => new([1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]);

    private float this[int row, int column] => m[column * 4 + row];

    public static Matrix operator *(Matrix a, Matrix b)
    {
        var r = new float[16];
        for (int c = 0; c < 4; c++)
            for (int row = 0; row < 4; row++)
                r[c * 4 + row] = a[row, 0] * b[0, c] + a[row, 1] * b[1, c] + a[row, 2] * b[2, c] + a[row, 3] * b[3, c];
        return new Matrix(r);
    }

    public Matrix Translated((float X, float Y, float Z) v) =>
        this * new Matrix([1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, v.X, v.Y, v.Z, 1]);

    public Matrix Scaled((float X, float Y, float Z) v) =>
        this * new Matrix([v.X, 0, 0, 0, 0, v.Y, 0, 0, 0, 0, v.Z, 0, 0, 0, 0, 1]);

    /// <summary>Поворот кватернионом (QMatrix4x4::rotate(QQuaternion)).</summary>
    public Matrix Rotated(Turn q)
    {
        float xx = q.X * q.X, yy = q.Y * q.Y, zz = q.Z * q.Z, xy = q.X * q.Y, xz = q.X * q.Z, yz = q.Y * q.Z, xw = q.X * q.W, yw = q.Y * q.W, zw = q.Z * q.W;
        return this * new Matrix([
            1 - 2 * (yy + zz), 2 * (xy + zw), 2 * (xz - yw), 0,
            2 * (xy - zw), 1 - 2 * (xx + zz), 2 * (yz + xw), 0,
            2 * (xz + yw), 2 * (yz - xw), 1 - 2 * (xx + yy), 0,
            0, 0, 0, 1]);
    }

    public (float X, float Y, float Z) Map(float x, float y, float z)
    {
        float w = this[3, 0] * x + this[3, 1] * y + this[3, 2] * z + this[3, 3];
        var (rx, ry, rz) = MapVector(x, y, z);
        (rx, ry, rz) = (rx + this[0, 3], ry + this[1, 3], rz + this[2, 3]);
        return w == 1 || w == 0 ? (rx, ry, rz) : (rx / w, ry / w, rz / w);
    }

    public (float X, float Y, float Z) MapVector(float x, float y, float z) =>
        (this[0, 0] * x + this[0, 1] * y + this[0, 2] * z, this[1, 0] * x + this[1, 1] * y + this[1, 2] * z, this[2, 0] * x + this[2, 1] * y + this[2, 2] * z);

    /// <summary>Длина столбца (оси объекта) — его масштаб по этой оси.</summary>
    public float ColumnLength(int column) => MathF.Sqrt(this[0, column] * this[0, column] + this[1, column] * this[1, column] + this[2, column] * this[2, column]);

    /// <summary>Обратная матрица (в двойной точности, как QMatrix4x4::inverted); null — необратима (масштаб 0).</summary>
    public Matrix? Inverted()
    {
        var a = m.Select(v => (double)v).ToArray();
        var inv = new double[16];
        inv[0] = a[5] * a[10] * a[15] - a[5] * a[11] * a[14] - a[9] * a[6] * a[15] + a[9] * a[7] * a[14] + a[13] * a[6] * a[11] - a[13] * a[7] * a[10];
        inv[4] = -a[4] * a[10] * a[15] + a[4] * a[11] * a[14] + a[8] * a[6] * a[15] - a[8] * a[7] * a[14] - a[12] * a[6] * a[11] + a[12] * a[7] * a[10];
        inv[8] = a[4] * a[9] * a[15] - a[4] * a[11] * a[13] - a[8] * a[5] * a[15] + a[8] * a[7] * a[13] + a[12] * a[5] * a[11] - a[12] * a[7] * a[9];
        inv[12] = -a[4] * a[9] * a[14] + a[4] * a[10] * a[13] + a[8] * a[5] * a[14] - a[8] * a[6] * a[13] - a[12] * a[5] * a[10] + a[12] * a[6] * a[9];
        inv[1] = -a[1] * a[10] * a[15] + a[1] * a[11] * a[14] + a[9] * a[2] * a[15] - a[9] * a[3] * a[14] - a[13] * a[2] * a[11] + a[13] * a[3] * a[10];
        inv[5] = a[0] * a[10] * a[15] - a[0] * a[11] * a[14] - a[8] * a[2] * a[15] + a[8] * a[3] * a[14] + a[12] * a[2] * a[11] - a[12] * a[3] * a[10];
        inv[9] = -a[0] * a[9] * a[15] + a[0] * a[11] * a[13] + a[8] * a[1] * a[15] - a[8] * a[3] * a[13] - a[12] * a[1] * a[11] + a[12] * a[3] * a[9];
        inv[13] = a[0] * a[9] * a[14] - a[0] * a[10] * a[13] - a[8] * a[1] * a[14] + a[8] * a[2] * a[13] + a[12] * a[1] * a[10] - a[12] * a[2] * a[9];
        inv[2] = a[1] * a[6] * a[15] - a[1] * a[7] * a[14] - a[5] * a[2] * a[15] + a[5] * a[3] * a[14] + a[13] * a[2] * a[7] - a[13] * a[3] * a[6];
        inv[6] = -a[0] * a[6] * a[15] + a[0] * a[7] * a[14] + a[4] * a[2] * a[15] - a[4] * a[3] * a[14] - a[12] * a[2] * a[7] + a[12] * a[3] * a[6];
        inv[10] = a[0] * a[5] * a[15] - a[0] * a[7] * a[13] - a[4] * a[1] * a[15] + a[4] * a[3] * a[13] + a[12] * a[1] * a[7] - a[12] * a[3] * a[5];
        inv[14] = -a[0] * a[5] * a[14] + a[0] * a[6] * a[13] + a[4] * a[1] * a[14] - a[4] * a[2] * a[13] - a[12] * a[1] * a[6] + a[12] * a[2] * a[5];
        inv[3] = -a[1] * a[6] * a[11] + a[1] * a[7] * a[10] + a[5] * a[2] * a[11] - a[5] * a[3] * a[10] - a[9] * a[2] * a[7] + a[9] * a[3] * a[6];
        inv[7] = a[0] * a[6] * a[11] - a[0] * a[7] * a[10] - a[4] * a[2] * a[11] + a[4] * a[3] * a[10] + a[8] * a[2] * a[7] - a[8] * a[3] * a[6];
        inv[11] = -a[0] * a[5] * a[11] + a[0] * a[7] * a[9] + a[4] * a[1] * a[11] - a[4] * a[3] * a[9] - a[8] * a[1] * a[7] + a[8] * a[3] * a[5];
        inv[15] = a[0] * a[5] * a[10] - a[0] * a[6] * a[9] - a[4] * a[1] * a[10] + a[4] * a[2] * a[9] + a[8] * a[1] * a[6] - a[8] * a[2] * a[5];
        double det = a[0] * inv[0] + a[1] * inv[4] + a[2] * inv[8] + a[3] * inv[12];
        if (Math.Abs(det) <= 1e-12) return null;
        return new Matrix([.. inv.Select(v => (float)(v / det))]);
    }

    public bool Equals(Matrix other) => m.AsSpan().SequenceEqual(other.m);

    public override bool Equals(object? obj) => obj is Matrix other && Equals(other);

    public override int GetHashCode() => m.Aggregate(0, (h, v) => HashCode.Combine(h, v));
}
