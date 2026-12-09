using System.Text.Json;

namespace PG.Core.Terrains;

/// <summary>
/// Правило раскраски земли, как маски по высоте и склону в Worldbuilding Unity: «на крутом — камень», «выше 40 м — снег».
/// Высоты — в метрах от самой земли, склон — в градусах. Blend — насколько мягкий край (в тех же единицах), Noise — рваный край (0…1)
/// размером NoiseScale метров, Strength — насколько правило перекрывает краску под ним.
/// </summary>
public sealed record PaintRule(int Layer, float MinHeight, float MaxHeight, float MinSlope, float MaxSlope, float Blend, float Noise, float NoiseScale, float Strength)
{
    public static IReadOnlyList<PaintRule> Read(JsonElement list) =>
        list.ValueKind != JsonValueKind.Array ? [] : list.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object).Select(e =>
        {
            var c = new ComponentReader(e);
            return new PaintRule((int)Math.Clamp(c.Float("Layer", 3), 1, TerrainData.Layers), c.Float("MinHeight", -1e5f), c.Float("MaxHeight", 1e5f),
                c.Float("MinSlope", 0), c.Float("MaxSlope", 90), Math.Max(0, c.Float("Blend", 2)), Math.Clamp(c.Float("Noise", 0), 0, 1),
                Math.Max(.01f, c.Float("NoiseScale", 8)), Math.Clamp(c.Float("Strength", 1), 0, 1));
        }).Where(r => r.Strength > 0).ToList();

    /// <summary>Насколько правило действует в точке: 0…1.</summary>
    public float Weight(float height, float slope, float x, float z)
    {
        float k = Band(height, MinHeight, MaxHeight, Blend) * Band(slope, MinSlope, MaxSlope, Blend);
        if (Noise > 0 && k > 0) k = Math.Clamp(k + (Smooth.Noise(x / NoiseScale, z / NoiseScale) - .5f) * 2 * Noise, 0, 1);
        return k * Strength;
    }

    /// <summary>1 внутри [low, high], плавно спадает до 0 за blend снаружи.</summary>
    private static float Band(float v, float low, float high, float blend)
    {
        if (v >= low && v <= high) return 1;
        if (blend <= 0) return 0;
        float outside = v < low ? low - v : v - high;
        float t = Math.Clamp(1 - outside / blend, 0, 1);
        return t * t * (3 - 2 * t);
    }

    /// <summary>
    /// Наложить правила по порядку поверх краски (по четыре доли на точку, в сумме 255). Краска не портится: правила считаются при каждой сборке.
    /// size — сторона земли в метрах.
    /// </summary>
    public static byte[] Apply(byte[] paint, float[] heights, int side, float size, IReadOnlyList<PaintRule> rules)
    {
        if (rules.Count == 0) return paint;
        var result = (byte[])paint.Clone();
        float step = size / (side - 1);
        Parallel.For(0, side, z =>
        {
            Span<float> w = stackalloc float[TerrainData.Layers];
            for (int x = 0; x < side; x++)
            {
                int at = z * side + x;
                for (int n = 0; n < w.Length; n++) w[n] = result[at * TerrainData.Layers + n];
                float h = heights[at], slope = SlopeAt(heights, side, step, x, z);
                foreach (var rule in rules)
                {
                    float k = rule.Weight(h, slope, x * step, z * step);
                    if (k <= 0) continue;
                    for (int n = 0; n < w.Length; n++) w[n] *= 1 - k;
                    w[rule.Layer - 1] += 255 * k;
                }
                Store(result, at, w);
            }
        });
        return result;
    }

    /// <summary>Крутизна склона в градусах по соседним точкам.</summary>
    public static float SlopeAt(float[] heights, int side, float step, int x, int z)
    {
        float H(int ax, int az) => heights[Math.Clamp(az, 0, side - 1) * side + Math.Clamp(ax, 0, side - 1)];
        float dx = (H(x + 1, z) - H(x - 1, z)) / (2 * step), dz = (H(x, z + 1) - H(x, z - 1)) / (2 * step);
        return MathF.Atan(MathF.Sqrt(dx * dx + dz * dz)) * 180 / MathF.PI;
    }

    /// <summary>Доли в сумме ровно 255: остаток от округления — самому большому.</summary>
    private static void Store(byte[] to, int at, Span<float> w)
    {
        float sum = 0;
        foreach (float v in w) sum += v;
        if (sum <= 0) return;
        int total = 0, biggest = 0;
        for (int n = 0; n < w.Length; n++)
        {
            int v = (int)(w[n] / sum * 255);
            to[at * TerrainData.Layers + n] = (byte)v;
            total += v;
            if (w[n] > w[biggest]) biggest = n;
        }
        to[at * TerrainData.Layers + biggest] = (byte)(to[at * TerrainData.Layers + biggest] + 255 - total);
    }
}

/// <summary>Гладкий шум от 0 до 1: одинаковый на всех компьютерах и при каждой сборке.</summary>
public static class Smooth
{
    public static float Noise(float x, float z)
    {
        int ix = (int)MathF.Floor(x), iz = (int)MathF.Floor(z);
        float fx = x - ix, fz = z - iz;
        fx = fx * fx * (3 - 2 * fx);
        fz = fz * fz * (3 - 2 * fz);
        float a = Hash(ix, iz), b = Hash(ix + 1, iz), c = Hash(ix, iz + 1), d = Hash(ix + 1, iz + 1);
        return a + (b - a) * fx + (c - a) * fz + (a - b - c + d) * fx * fz;
    }

    private static float Hash(int x, int z)
    {
        uint h = (uint)(x * 374761393 + z * 668265263);
        h = (h ^ (h >> 13)) * 1274126177;
        return ((h ^ (h >> 16)) & 0xffffff) / (float)0xffffff;
    }
}
