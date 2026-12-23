using PG.Core.Sky;
using Xunit;

namespace PG.Core.Tests;

/// <summary>Шум облаков: без шва по краям (облака повторяются незаметно), не ровный, быстро считается.</summary>
public sealed class CloudNoiseTests
{
    private const int Size = 32;
    private static readonly byte[] Noise = CloudNoise.Make(Size);

    private static int At(int x, int y, int z, int channel) => Noise[((z * Size + y) * Size + x) * 4 + channel];

    [Fact]
    public void EdgesMeetWithoutASeam()
    {
        for (int channel = 0; channel < 4; channel++)
        {
            double across = 0;
            double inside = 0;
            for (int z = 0; z < Size; z++)
            for (int y = 0; y < Size; y++)
            {
                across += Math.Abs(At(Size - 1, y, z, channel) - At(0, y, z, channel));
                inside += Math.Abs(At(Size / 2, y, z, channel) - At(Size / 2 + 1, y, z, channel));
            }
            Assert.True(across < inside * 1.6 + Size * Size, $"channel {channel}: across the edge {across}, inside {inside}");
        }
    }

    [Fact]
    public void ItIsNotFlat()
    {
        for (int channel = 0; channel < 4; channel++)
        {
            int lowest = 255;
            int highest = 0;
            for (int i = channel; i < Noise.Length; i += 4)
            {
                lowest = Math.Min(lowest, Noise[i]);
                highest = Math.Max(highest, Noise[i]);
            }
            Assert.True(highest - lowest > 100, $"channel {channel}: {lowest}…{highest}");
        }
    }

    [Fact]
    public void FullSizeIsQuick()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        CloudNoise.Make(64);
        Assert.True(clock.ElapsedMilliseconds < 3000, $"{clock.ElapsedMilliseconds} ms");
    }
}
