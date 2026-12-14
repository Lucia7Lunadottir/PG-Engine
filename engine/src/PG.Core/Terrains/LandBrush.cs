using System.Numerics;

namespace PG.Core.Terrains;

/// <summary>Какие точки земли изменились, включительно.</summary>
public readonly record struct LandArea(int X0, int Z0, int X1, int Z1)
{
    public static LandArea None => new(int.MaxValue, int.MaxValue, -1, -1);

    public bool Empty => X1 < X0 || Z1 < Z0;

    public LandArea And(LandArea other) => other.Empty ? this : Empty ? other : new(Math.Min(X0, other.X0), Math.Min(Z0, other.Z0), Math.Max(X1, other.X1), Math.Max(Z1, other.Z1));

    /// <summary>Прямоугольники задевают друг друга.</summary>
    public bool Touches(LandArea other) => !Empty && !other.Empty && X0 <= other.X1 && other.X0 <= X1 && Z0 <= other.Z1 && other.Z0 <= Z1;
}

/// <summary>Кисти по земле для идущей игры: те же, что в редакторе (editor: core/terrain.py). at — место от середины земли.</summary>
public static class LandBrush
{
    public static LandArea Raise(float[] heights, int side, float size, Vector2 at, float radius, float amount) =>
        Each(side, size, at, radius, (i, force) => heights[i] += amount * force);

    /// <summary>Выровнять до высоты level.</summary>
    public static LandArea Flatten(float[] heights, int side, float size, Vector2 at, float radius, float level, float strength) =>
        Each(side, size, at, radius, (i, force) => heights[i] += (level - heights[i]) * Math.Clamp(force * strength, 0, 1));

    public static LandArea Smooth(float[] heights, int side, float size, Vector2 at, float radius, float strength)
    {
        var old = (float[])heights.Clone();
        return Each(side, size, at, radius, (i, force) =>
        {
            int x = i % side, z = i / side;
            float sum = 0;
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                    sum += old[Math.Clamp(z + dz, 0, side - 1) * side + Math.Clamp(x + dx, 0, side - 1)];
            heights[i] += (sum / 9 - heights[i]) * Math.Clamp(force * strength, 0, 1);
        });
    }

    /// <summary>Покрасить слоем с нуля. paint — по восемь долей на точку (TerrainData.Weights).</summary>
    public static LandArea Paint(byte[] paint, int side, float size, Vector2 at, float radius, int layer, float strength) =>
        Each(side, size, at, radius, (i, force) =>
        {
            for (int n = 0; n < TerrainData.Layers; n++)
            {
                float goal = n == layer ? 255 : 0, now = paint[i * TerrainData.Layers + n], step = (goal - now) * Math.Clamp(force * strength, 0, 1);
                paint[i * TerrainData.Layers + n] = (byte)Math.Clamp(now + MathF.CopySign(MathF.Ceiling(MathF.Abs(step)), step), 0, 255);
            }
        });

    /// <summary>Высота в этом месте; null — мимо земли.</summary>
    public static float? Height(float[] heights, int side, float size, Vector2 at)
    {
        float u = (at.X / size + .5f) * (side - 1), v = (at.Y / size + .5f) * (side - 1);
        if (!(u >= 0 && v >= 0 && u <= side - 1 && v <= side - 1)) return null;
        int x = Math.Min((int)u, side - 2), z = Math.Min((int)v, side - 2);
        float fx = u - x, fz = v - z;
        float top = heights[z * side + x] * (1 - fx) + heights[z * side + x + 1] * fx, low = heights[(z + 1) * side + x] * (1 - fx) + heights[(z + 1) * side + x + 1] * fx;
        return top * (1 - fz) + low * fz;
    }

    /// <summary>force — сила кисти: 1 в середине, 0 за радиусом.</summary>
    private static LandArea Each(int side, float size, Vector2 at, float radius, Action<int, float> change)
    {
        if (!(radius > 0) || !float.IsFinite(at.X) || !float.IsFinite(at.Y)) return LandArea.None;
        float step = size / (side - 1);
        int Low(float v) => Math.Clamp((int)MathF.Ceiling((v - radius) / step + (side - 1) / 2f), 0, side);
        int High(float v) => Math.Clamp((int)MathF.Floor((v + radius) / step + (side - 1) / 2f), -1, side - 1);
        var area = new LandArea(Low(at.X), Low(at.Y), High(at.X), High(at.Y));
        if (area.Empty) return LandArea.None;
        for (int z = area.Z0; z <= area.Z1; z++)
            for (int x = area.X0; x <= area.X1; x++)
            {
                float dx = (x - (side - 1) / 2f) * step - at.X, dz = (z - (side - 1) / 2f) * step - at.Y, left = 1 - (dx * dx + dz * dz) / (radius * radius);
                if (left > 0) change(z * side + x, left * left);
            }
        return area;
    }
}
