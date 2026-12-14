using System.Numerics;

namespace PG.Core.Baking;

/// <summary>Насколько светло вокруг камеры: несколько лучей по цветным кубикам на процессоре. Нужно туману: в тёмной комнате он тоже тёмный.</summary>
public static class EyeLight
{
    private const int Rays = 64, MostSteps = 512;
    private const float Albedo = .3f;           // какой свет, в среднем, отдаёт земля под открытым небом

    /// <summary>1 — как под открытым небом, 0 — полная темнота; по каналам. volumes — от мелких кубиков к крупным.</summary>
    public static Vector3 Around(IReadOnlyList<ColorCells> volumes, Vector3 eye, Func<Vector3, Vector3> sky)
    {
        Vector3 above = Vector3.Zero, seen = Vector3.Zero, colors = Vector3.Zero, open = Vector3.Zero;
        int up = 0;
        for (int i = 0; i < Rays; i++)
        {
            var way = Direction(i);
            var light = sky(way);
            if (way.Y > 0) (above, up) = (above + light, up + 1);
            if (Hit(volumes, eye, way) is not { } hit) (seen, open) = (seen + light, open + Vector3.One);
            else (seen, colors) = (seen + hit.Glow, colors + hit.Color);
        }
        above /= Math.Max(1, up);
        var usual = above * (1 + Albedo) / 2;                           // открытое небо сверху, земля снизу
        seen = (seen + colors * above * (open / Rays)) / Rays;          // предметы освещены настолько, насколько видно небо
        return Vector3.Clamp(seen / Vector3.Max(usual, new Vector3(1e-4f)), Vector3.Zero, Vector3.One);
    }

    private static Vector3 Direction(int i)
    {
        float y = 1 - 2 * (i + .5f) / Rays, side = MathF.Sqrt(Math.Max(0, 1 - y * y)), turn = i * 2.399963f;
        return new Vector3(MathF.Cos(turn) * side, y, MathF.Sin(turn) * side);
    }

    private static (Vector3 Color, Vector3 Glow)? Hit(IReadOnlyList<ColorCells> volumes, Vector3 from, Vector3 way)
    {
        float far = 0;
        bool empty = false;         // камера могла оказаться внутри кубика: сначала выйти наружу
        foreach (var v in volumes)
            for (int i = 0; i < MostSteps; i++, far += v.Size * .5f)
            {
                var at = (from + way * far - v.Start) / v.Size;
                if (at.X < 0 || at.Y < 0 || at.Z < 0 || at.X >= v.X || at.Y >= v.Y || at.Z >= v.Z) break;
                int cell = (int)at.X + v.X * ((int)at.Y + v.Y * (int)at.Z);
                if (v.Cells[cell] == 0) empty = true;
                else if (empty)
                    return (new Vector3(v.Cells[cell] & 255, v.Cells[cell] >> 8 & 255, v.Cells[cell] >> 16 & 255) / 255, ColorCells.Unpack(v.Glows[cell]));
            }
        return null;
    }
}
