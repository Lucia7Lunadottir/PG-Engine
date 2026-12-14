using System.Numerics;

namespace PG.Core.Baking;

/// <summary>Сцена цветными кубиками: грубо, зато луч проходит по ней быстро. 0 — пусто; иначе цвет, по байту на канал, и 255 сверху.
/// Glows — как светится кубик: по байту на канал, сверху — степень двойки, на которую их умножить (Pack).</summary>
public sealed record ColorCells(Vector3 Start, int X, int Y, int Z, float Size, uint[] Cells, uint[] Glows)
{
    public const int Most = 1 << 20;

    [ThreadStatic] private static (Vector3[] Sums, Vector3[] Shines, int[] Counts) draft;

    /// <summary>Чистые черновики. Одни и те же: камера едет, кубики считают часто, а это десятки мегабайт мусора.</summary>
    private static (Vector3[], Vector3[], int[]) Draft(int size)
    {
        if (draft.Counts is null || draft.Counts.Length < size)
            draft = (new Vector3[size], new Vector3[size], new int[size]);
        Array.Clear(draft.Sums, 0, size);
        Array.Clear(draft.Shines, 0, size);
        Array.Clear(draft.Counts, 0, size);
        return draft;
    }

    public static ColorCells Make(BakeScene scene, Vector3 low, Vector3 size, float cell)
    {
        while (size.X / cell * (size.Y / cell) * (size.Z / cell) > Most * .9f) cell *= 1.1f;
        (low, size) = (low - new Vector3(cell * 2), size + new Vector3(cell * 4));       // пол бывает ровно на границе
        int x = Math.Max(1, (int)MathF.Ceiling(size.X / cell)), y = Math.Max(1, (int)MathF.Ceiling(size.Y / cell)), z = Math.Max(1, (int)MathF.Ceiling(size.Z / cell));
        int total = x * y * z;
        var (sums, shines, counts) = Draft(total);
        var high = low + new Vector3(x, y, z) * cell;
        for (int t = 0; t < scene.Colors.Length; t++)
        {
            Vector3 a = scene.Points[t * 3], b = scene.Points[t * 3 + 1], c = scene.Points[t * 3 + 2];
            var (near, far) = (Vector3.Min(a, Vector3.Min(b, c)), Vector3.Max(a, Vector3.Max(b, c)));
            if (near.X > high.X || near.Y > high.Y || near.Z > high.Z || far.X < low.X || far.Y < low.Y || far.Z < low.Z)
                continue;
            // кубик красят точки треугольника, взятые чаще, чем сами кубики; лежащие на самой границе сдвигаем внутрь поверхности
            var normal = Vector3.Cross(b - a, c - a);
            var inside = normal.LengthSquared() > 1e-12f ? Vector3.Normalize(normal) * cell * -.02f : Vector3.Zero;
            int steps = Math.Clamp((int)MathF.Ceiling(Math.Max((b - a).Length(), Math.Max((c - a).Length(), (c - b).Length())) / (cell * .5f)), 1, 4096);
            for (int i = 0; i <= steps; i++)
                for (int k = 0; k <= steps - i; k++)
                {
                    var at = (a + (b - a) * ((float)i / steps) + (c - a) * ((float)k / steps) + inside - low) / cell;
                    if (at.X < 0 || at.Y < 0 || at.Z < 0 || at.X >= x || at.Y >= y || at.Z >= z) continue;
                    int cellAt = (int)at.X + x * ((int)at.Y + y * (int)at.Z);
                    sums[cellAt] += scene.Colors[t];
                    if (scene.Glows is { } glow) shines[cellAt] += glow[t];
                    counts[cellAt]++;
                }
        }
        var (cells, glows) = (CellArrays.Take(total), CellArrays.Take(total));
        for (int i = 0; i < total; i++)
        {
            if (counts[i] == 0) continue;
            var color = Vector3.Clamp(sums[i] / counts[i], Vector3.Zero, Vector3.One) * 255;
            cells[i] = (uint)color.X | (uint)color.Y << 8 | (uint)color.Z << 16 | 255u << 24;
            glows[i] = Pack(shines[i] / counts[i]);
        }
        return new ColorCells(low, x, y, z, cell, cells, glows);
    }

    /// <summary>
    /// Кубики больше не нужны (их заменили новые): массивы вернутся в запас и достанутся следующей раскладке.
    /// После этого читать Cells и Glows нельзя.
    /// </summary>
    public void Release()
    {
        CellArrays.Give(Cells);
        CellArrays.Give(Glows);
    }

    private const int Middle = 128;

    public static Vector3 Unpack(uint p) => p == 0 ? Vector3.Zero : new Vector3(p & 255, p >> 8 & 255, p >> 16 & 255) / 255 * MathF.Pow(2, (int)(p >> 24) - Middle);

    /// <summary>Свечение бывает куда ярче единицы, поэтому к цвету хранится общий множитель.</summary>
    public static uint Pack(Vector3 light)
    {
        float most = Math.Max(light.X, Math.Max(light.Y, light.Z));
        if (!(most > 1e-6f) || !float.IsFinite(most)) return 0;
        int power = Math.Clamp((int)MathF.Ceiling(MathF.Log2(most)), -20, 20);
        var part = Vector3.Clamp(light / MathF.Pow(2, power), Vector3.Zero, Vector3.One) * 255 + new Vector3(.5f);
        return (uint)part.X | (uint)part.Y << 8 | (uint)part.Z << 16 | (uint)(power + Middle) << 24;
    }
}
