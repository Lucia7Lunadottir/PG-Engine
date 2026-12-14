using System.Numerics;

namespace PG.Core.Terrains;

/// <summary>Что земля знает о точке: высота (в мире), крутизна в градусах и доли четырёх слоёв краски (0…1).</summary>
public readonly record struct LandSample(float Height, float Slope, float[] Layers);

/// <summary>
/// Рассыпка по правилам, как scattering: камни, кусты, деревья там, где подходит земля.
/// Места не хранятся в сцене, а считаются заново из правил: поменяла землю или правило — рассыпка следует за ней.
/// Одинаковый Seed — одинаковые места на любом компьютере.
/// </summary>
public sealed record ScatterRule(Vector2 Area, float Density, float Spacing, int Seed, int Layer, float LayerAmount,
    float MinHeight, float MaxHeight, float MinSlope, float MaxSlope, float MinScale, float MaxScale, bool Turn)
{
    public static ScatterRule Read(ComponentReader c) => new(
        Vector2.Max(c.Vector2("Area", new(50, 50)), new Vector2(.5f)), Math.Max(0, c.Float("Density", 2)), Math.Max(.05f, c.Float("Spacing", 1)), (int)c.Float("Seed", 1),
        (int)Math.Clamp(c.Float("Layer", 0), 0, TerrainData.Layers), Math.Clamp(c.Float("LayerAmount", .5f), 0, 1),
        c.Float("MinHeight", -1e5f), c.Float("MaxHeight", 1e5f), c.Float("MinSlope", 0), c.Float("MaxSlope", 30),
        Math.Max(.01f, c.Float("MinScale", .8f)), Math.Max(.01f, c.Float("MaxScale", 1.2f)), c.Bool("Turn", true));

    /// <summary>
    /// Больше деревьев в одной рассыпке не бывает. Она не сохраняется в сцену (места считаются из правил заново), поэтому
    /// и предел выше, чем у леса кистью (<see cref="TreeData.Most"/>): лес в 5 км² — 250–500 тысяч деревьев.
    /// </summary>
    public const int Most = 1_000_000;

    /// <summary>
    /// Места вокруг center (в мире) — относительно него, как у леса. sample — что земля знает о точке мира; null — земли там нет.
    /// </summary>
    public List<TreePlace> Generate(Vector2 center, Func<float, float, LandSample?> sample)
    {
        var result = new List<TreePlace>();
        if (Density <= 0) return result;
        float cell = MathF.Max(Spacing, MathF.Sqrt(100f / Density)), chance = Density * cell * cell / 100f;      // клетка на одного кандидата
        int across = (int)MathF.Ceiling(Area.X / cell), down = (int)MathF.Ceiling(Area.Y / cell);
        // больше Most не сажаем, но реже по всей площади, а не полосой: раньше 100 000 кончались на первых рядах, и лес
        // в 5 км² рос полосой у края, а в середине было поле (её проверка 10.12)
        chance *= MathF.Min(1, Most / MathF.Max(1, (float)across * down * chance));
        for (int iz = 0; iz < down && result.Count < Most; iz++)
            for (int ix = 0; ix < across && result.Count < Most; ix++)
            {
                if (Random(ix, iz, 0) > chance) continue;
                // дрожание внутри клетки, но не ближе Spacing к соседям: от края клетки отступ в половину
                float free = MathF.Max(0, cell - Spacing);
                float x = -Area.X / 2 + ix * cell + Spacing / 2 + Random(ix, iz, 1) * free, z = -Area.Y / 2 + iz * cell + Spacing / 2 + Random(ix, iz, 2) * free;
                if (MathF.Abs(x) > Area.X / 2 || MathF.Abs(z) > Area.Y / 2 || sample(center.X + x, center.Y + z) is not { } land || !Fits(land, Random(ix, iz, 3)))
                    continue;
                float scale = MinScale + (MaxScale - MinScale) * Random(ix, iz, 4);
                result.Add(new TreePlace(x, z, Turn ? Random(ix, iz, 5) * MathF.Tau : 0, scale));
            }
        return result;
    }

    /// <summary>Подходит ли земля. roll — случайное число: доля слоя работает как вероятность возле края слоя.</summary>
    public bool Fits(LandSample land, float roll)
    {
        if (land.Height < MinHeight || land.Height > MaxHeight || land.Slope < MinSlope || land.Slope > MaxSlope)
            return false;
        if (Layer == 0) return true;
        float share = Layer <= land.Layers.Length ? land.Layers[Layer - 1] : 0;
        return share >= LayerAmount && roll <= share;
    }

    private float Random(int x, int z, int salt)
    {
        uint h = (uint)(x * 73856093 ^ z * 19349663 ^ salt * 83492791 ^ Seed * 2654435761u);
        h ^= h >> 15;
        h *= 2246822519u;
        h ^= h >> 13;
        h *= 3266489917u;
        h ^= h >> 16;
        return (h & 0xffffff) / (float)0x1000000;
    }
}
