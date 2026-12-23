using System.Numerics;

namespace PG.Core.Sky;

/// <summary>
/// Шум формы облаков — объёмная картинка size³, повторяется по краям без шва (как у облаков Horizon Zero Dawn и Unreal).
/// Считается один раз на процессоре, дальше видеокарта только читает её.
/// R — Перлин-Ворли: мягкие клубы (Перлин), собранные в «капусту» (Ворли); G, B, A — Ворли всё мельче: ими края клубов
/// выедаются, и облако становится пушистым, а не гладким шаром.
/// </summary>
public static class CloudNoise
{
    /// <summary>Четыре байта на точку (R, G, B, A), точки — по X, потом Y, потом Z.</summary>
    public static byte[] Make(int size)
    {
        var data = new byte[size * size * size * 4];
        var coarse = new Worley(4, 1);
        var middle = new Worley(8, 2);
        var fine = new Worley(16, 3);
        var finest = new Worley(24, 4);
        for (int z = 0; z < size; z++)
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            var point = new Vector3(x, y, z) / size;
            float soft = Perlin.Layers(point, 4, 4);
            float lumps = 1 - coarse.Distance(point);
            float shape = Remap(soft, lumps - 1, 1, 0, 1);
            int at = ((z * size + y) * size + x) * 4;
            data[at] = Byte(shape);
            data[at + 1] = Byte(1 - middle.Distance(point));
            data[at + 2] = Byte(1 - fine.Distance(point));
            data[at + 3] = Byte(1 - finest.Distance(point));
        }
        return data;
    }

    private static float Remap(float value, float fromLow, float fromHigh, float toLow, float toHigh) =>
        toLow + (value - fromLow) / Math.Max(fromHigh - fromLow, 1e-5f) * (toHigh - toLow);

    private static byte Byte(float value) => (byte)Math.Clamp((int)MathF.Round(value * 255), 0, 255);

    /// <summary>Ворли: расстояние до ближайшей из случайных точек, по одной в каждой клетке решётки cells³ (по краям — та же решётка).</summary>
    private sealed class Worley
    {
        private readonly int cells;
        private readonly Vector3[] points;

        public Worley(int cells, int seed)
        {
            this.cells = cells;
            points = new Vector3[cells * cells * cells];
            var random = new Random(seed);
            for (int i = 0; i < points.Length; i++)
                points[i] = new Vector3(random.NextSingle(), random.NextSingle(), random.NextSingle());
        }

        /// <summary>0 — на точке, 1 — далеко (в долях клетки, не больше 1).</summary>
        public float Distance(Vector3 place)
        {
            var scaled = place * cells;
            int cellX = (int)MathF.Floor(scaled.X);
            int cellY = (int)MathF.Floor(scaled.Y);
            int cellZ = (int)MathF.Floor(scaled.Z);
            float nearest = float.MaxValue;
            for (int offsetZ = -1; offsetZ <= 1; offsetZ++)
            for (int offsetY = -1; offsetY <= 1; offsetY++)
            for (int offsetX = -1; offsetX <= 1; offsetX++)
            {
                int x = cellX + offsetX;
                int y = cellY + offsetY;
                int z = cellZ + offsetZ;
                var point = points[Wrap(z) * cells * cells + Wrap(y) * cells + Wrap(x)] + new Vector3(x, y, z);
                nearest = MathF.Min(nearest, Vector3.DistanceSquared(point, scaled));
            }
            return MathF.Min(MathF.Sqrt(nearest), 1f);
        }

        private int Wrap(int value) => ((value % cells) + cells) % cells;
    }

    /// <summary>Перлин с повтором через period клеток.</summary>
    private static class Perlin
    {
        /// <summary>Несколько слоёв всё мельче (вдвое) и слабее (вдвое): 0…1.</summary>
        public static float Layers(Vector3 place, int period, int count)
        {
            float sum = 0;
            float weight = .5f;
            float total = 0;
            for (int layer = 0; layer < count; layer++)
            {
                int scale = period << layer;
                sum += Noise(place * scale, scale) * weight;
                total += weight;
                weight *= .5f;
            }
            return Math.Clamp(sum / total * .5f + .5f, 0, 1);
        }

        private static float Noise(Vector3 place, int period)
        {
            int x = (int)MathF.Floor(place.X);
            int y = (int)MathF.Floor(place.Y);
            int z = (int)MathF.Floor(place.Z);
            var inside = place - new Vector3(x, y, z);
            var smooth = new Vector3(Fade(inside.X), Fade(inside.Y), Fade(inside.Z));
            float Corner(int cornerX, int cornerY, int cornerZ)
            {
                var gradient = Gradient(x + cornerX, y + cornerY, z + cornerZ, period);
                return Vector3.Dot(gradient, inside - new Vector3(cornerX, cornerY, cornerZ));
            }
            float bottomNear = Lerp(Corner(0, 0, 0), Corner(1, 0, 0), smooth.X);
            float bottomFar = Lerp(Corner(0, 0, 1), Corner(1, 0, 1), smooth.X);
            float topNear = Lerp(Corner(0, 1, 0), Corner(1, 1, 0), smooth.X);
            float topFar = Lerp(Corner(0, 1, 1), Corner(1, 1, 1), smooth.X);
            float bottom = Lerp(bottomNear, bottomFar, smooth.Z);
            float top = Lerp(topNear, topFar, smooth.Z);
            return Lerp(bottom, top, smooth.Y);
        }

        private static Vector3 Gradient(int x, int y, int z, int period)
        {
            uint hash = Mix((uint)Wrap(x, period) * 73856093u ^ (uint)Wrap(y, period) * 19349663u ^ (uint)Wrap(z, period) * 83492791u);
            float angle = (hash & 0xffff) / 65535f * MathF.Tau;
            float height = (hash >> 16) / 65535f * 2 - 1;
            float flat = MathF.Sqrt(1 - height * height);
            return new Vector3(MathF.Cos(angle) * flat, height, MathF.Sin(angle) * flat);
        }

        private static int Wrap(int value, int period) => ((value % period) + period) % period;

        private static uint Mix(uint value)
        {
            value ^= value >> 16;
            value *= 0x7feb352d;
            value ^= value >> 15;
            value *= 0x846ca68b;
            value ^= value >> 16;
            return value;
        }

        private static float Fade(float value) => value * value * value * (value * (value * 6 - 15) + 10);

        private static float Lerp(float from, float to, float amount) => from + (to - from) * amount;
    }
}
