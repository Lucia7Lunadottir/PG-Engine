using System.IO.Compression;

namespace PG.Core.Terrains;

/// <summary>Земля для кисти: сетка высот side × side (от низа земли), доли восьми слоёв краски, размер, середина в мире.</summary>
public sealed class LandGrid(float[] heights, byte[] paint, int side, float size, float centerX, float centerY, float centerZ)
{
    public float[] Heights { get; } = heights;

    /// <summary>По восемь долей на точку (слои 1–8).</summary>
    public byte[] Paint { get; } = paint;

    public int Side { get; } = side;
    public int Cells => Side - 1;
    public float Size { get; } = size;
    public float CenterX { get; } = centerX;
    public float CenterY { get; } = centerY;
    public float CenterZ { get; } = centerZ;
    public double Step => (double)Size / Cells;

    /// <summary>Земля из значений компонента Terrain.</summary>
    public static LandGrid Of(ComponentReader c, float x, float y, float z)
    {
        int side = TerrainData.Side(c);
        return new LandGrid(TerrainData.Heights(c.Text("Heights", ""), side), TerrainData.Weights(c, side), side, c.Float("Size", 50), x, y, z);
    }
}

/// <summary>Какие ряды (по z) и столбцы (по x) сетки задевает кисть.</summary>
public readonly record struct BrushWindow(int Row0, int Row1, int Column0, int Column1)
{
    public bool IsEmpty => Row1 <= Row0 || Column1 <= Column0;
}

/// <summary>
/// Кисть земли: лепка (Raise, Lower, Smooth, Flatten, SetHeight) и краска (Paint) формы Soft, Hard или Noise.
/// Касание меняет только окно под кистью; весь мазок — одна отмена (её собирает редактор).
/// Перенос с Python (editor: core/land/terrain.py, TerrainBrush и brushed) — сверено на одинаковых мазках.
/// </summary>
public static class TerrainBrush
{
    public static readonly string[] Brushes = ["Raise", "Lower", "Smooth", "Flatten", "SetHeight", "Paint"];
    public static readonly string[] Shapes = ["Soft", "Hard", "Noise"];

    /// <summary>Часть сетки, которую задевает кисть, с запасом в две точки.</summary>
    public static BrushWindow Window(LandGrid land, double x, double z, double radius)
    {
        (int, int) Part(double at, double center)
        {
            double low = (at - center - radius) / land.Step + land.Cells / 2.0, high = (at - center + radius) / land.Step + land.Cells / 2.0;
            return (Math.Max(0, (int)low - 2), Math.Max(0, Math.Min(land.Cells + 1, (int)high + 4)));
        }
        var (r0, r1) = Part(z, land.CenterZ);
        var (c0, c1) = Part(x, land.CenterX);
        return new BrushWindow(r0, r1, c0, c1);
    }

    /// <summary>Сила кисти в точках окна (ряд за рядом): 1 в центре, 0 за радиусом.</summary>
    public static double[] Falloff(LandGrid land, double x, double z, double radius, BrushWindow w, string shape)
    {
        int columns = w.Column1 - w.Column0;
        var result = new double[(w.Row1 - w.Row0) * columns];
        for (int r = w.Row0; r < w.Row1; r++)
            for (int c = w.Column0; c < w.Column1; c++)
            {
                double gx = Axis(land, c) + land.CenterX, gz = Axis(land, r) + land.CenterZ;
                double d2 = ((gx - x) * (gx - x) + (gz - z) * (gz - z)) / (radius * radius);
                result[(r - w.Row0) * columns + c - w.Column0] = shape switch
                {
                    "Hard" => Math.Clamp((1 - Math.Sqrt(d2)) / .15, 0, 1),
                    "Noise" => Math.Pow(Math.Clamp(1 - d2, 0, 1), 2) * Noise(gx * 6 / radius, gz * 6 / radius),
                    _ => Math.Pow(Math.Clamp(1 - d2, 0, 1), 2),
                };
            }
        return result;
    }

    /// <summary>Координата столбца или ряда сетки от середины земли (как numpy.linspace).</summary>
    private static double Axis(LandGrid land, int n) => -land.Size / 2.0 + (double)land.Size * n / land.Cells;

    private static double Hash(long x, long z)
    {
        long h = (x * 374761393 + z * 668265263) & 0xFFFFFFFF;
        h = ((h ^ (h >> 13)) * 1274126177) & 0xFFFFFFFF;
        return (h ^ (h >> 16)) / (double)0xFFFFFFFF;
    }

    /// <summary>Гладкий шум 0…1 по координатам мира.</summary>
    private static double Noise(double x, double z)
    {
        long ix = (long)Math.Floor(x), iz = (long)Math.Floor(z);
        double fx = x - ix, fz = z - iz;
        (fx, fz) = (fx * fx * (3 - 2 * fx), fz * fz * (3 - 2 * fz));
        double a = Hash(ix, iz), b = Hash(ix + 1, iz), c = Hash(ix, iz + 1), d = Hash(ix + 1, iz + 1);
        return a + (b - a) * fx + (c - a) * fz + (a - b - c + d) * fx * fz;
    }

    /// <summary>
    /// Одно касание кисти. level — высота в мире, к которой ведут Flatten и SetHeight; layer — слой краски с нуля.
    /// Меняет сетки земли на месте; возвращает задетое окно (пустое — мимо земли).
    /// </summary>
    public static BrushWindow Touch(LandGrid land, string brush, double x, double z, double radius, double strength, double level, int layer, string shape)
    {
        var w = Window(land, x, z, radius);
        if (w.IsEmpty) return w;
        var force = Falloff(land, x, z, radius, w, shape);
        for (int i = 0; i < force.Length; i++) force[i] *= strength;
        int columns = w.Column1 - w.Column0, rows = w.Row1 - w.Row0;
        int At(int r, int c) => (w.Row0 + r) * land.Side + w.Column0 + c;
        if (brush == "Paint")
        {
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < columns; c++)
                {
                    double k = Math.Clamp(force[r * columns + c], 0, 1);
                    if (k <= 0) continue;
                    int p = At(r, c) * TerrainData.Layers;
                    for (int n = 0; n < TerrainData.Layers; n++)
                    {
                        double goal = n == layer ? 255 : 0, now = land.Paint[p + n], step = Math.CopySign(Math.Ceiling(Math.Abs((goal - now) * k)), goal - now);
                        land.Paint[p + n] = (byte)Math.Clamp(Math.Round(now + step, MidpointRounding.ToEven), 0, 255);
                    }
                }
            return w;
        }
        var before = new double[rows * columns];
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < columns; c++) before[r * columns + c] = land.Heights[At(r, c)];
        double target = level - land.CenterY;
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < columns; c++)
            {
                double h = before[r * columns + c], f = force[r * columns + c];
                double result = brush switch
                {
                    "Raise" => h + f,
                    "Lower" => h - f,
                    "Smooth" => h + (Mean(before, rows, columns, r, c) - h) * Math.Clamp(f, 0, 1),
                    _ => h + (target - h) * Math.Clamp(f, 0, 1),         // Flatten и SetHeight
                };
                land.Heights[At(r, c)] = (float)result;
            }
        return w;
    }

    /// <summary>Среднее 3 × 3 вокруг точки окна; за краем окна — крайняя точка (как numpy.pad edge).</summary>
    private static double Mean(double[] values, int rows, int columns, int r, int c)
    {
        double sum = 0;
        for (int dr = -1; dr <= 1; dr++)
            for (int dc = -1; dc <= 1; dc++)
                sum += values[Math.Clamp(r + dr, 0, rows - 1) * columns + Math.Clamp(c + dc, 0, columns - 1)];
        return sum / 9;
    }

    // --- строки сцены ----------------------------------------------------------------------------

    /// <summary>
    /// Строка сетки полосами по <see cref="TerrainData.BandRows"/> рядов («2:» и полосы через запятую). old и rows — прежняя
    /// строка и задетые ряды: нетронутые полосы берутся из неё готовыми, так мазок по большой земле не перепаковывает всё.
    /// </summary>
    public static string Encode(ReadOnlySpan<byte> grid, int side, int pointBytes, string old = "", int row0 = 0, int row1 = -1)
    {
        int count = (side + TerrainData.BandRows - 1) / TerrainData.BandRows;
        string[] ready;
        if (TerrainData.Bands(old) is { } bands && row1 >= 0 && bands.Length == count) ready = (string[])bands.Clone();
        else (ready, row0, row1) = (new string[count], 0, side);        // старая строка не полосами или другого размера — всё заново
        for (int n = row0 / TerrainData.BandRows; n < (row1 + TerrainData.BandRows - 1) / TerrainData.BandRows; n++)
        {
            int from = n * TerrainData.BandRows, to = Math.Min(side, from + TerrainData.BandRows);
            ready[n] = Pack(grid.Slice(from * side * pointBytes, (to - from) * side * pointBytes));
        }
        return "2:" + string.Join(",", ready);
    }

    private static string Pack(ReadOnlySpan<byte> rows)
    {
        using var result = new MemoryStream();
        using (var zip = new ZLibStream(result, CompressionLevel.Fastest, true)) zip.Write(rows);
        return Convert.ToBase64String(result.ToArray());
    }

    /// <summary>Строка поля Heights после касания (окно w задело эти ряды).</summary>
    public static string HeightsText(LandGrid land, string old, BrushWindow w) =>
        Encode(System.Runtime.InteropServices.MemoryMarshal.AsBytes(land.Heights.AsSpan()), land.Side, sizeof(float), old, w.Row0, w.Row1);

    /// <summary>Строки полей Paint и Paint2 после касания; Paint2 — только если слои 5–8 где-то есть или поле уже было.</summary>
    public static (string Paint, string? Paint2) PaintText(LandGrid land, string oldPaint, string oldPaint2, BrushWindow w)
    {
        var (low, high) = TerrainData.Split(land.Paint);
        var paint = Encode(low, land.Side, TerrainData.PerField, oldPaint, w.Row0, w.Row1);
        bool more = oldPaint2.Length > 0 || Array.Exists(high, b => b != 0);
        return (paint, more ? Encode(high, land.Side, TerrainData.PerField, oldPaint2, w.Row0, w.Row1) : null);
    }
}
