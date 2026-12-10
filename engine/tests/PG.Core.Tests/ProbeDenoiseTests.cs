using System.Numerics;
using PG.Core.Baking;
using Xunit;

namespace PG.Core.Tests;

/// <summary>Её слова 10.12: «шумоподавитель — самый главный инструмент в случае освещения». Рябь сглаживается, стена — нет.</summary>
public sealed class ProbeDenoiseTests
{
    private static Probe Light(float v) => new(new Vector4(0, 0, 0, v), new Vector4(0, 0, 0, v), new Vector4(0, 0, 0, v));

    [Fact]
    public void Smooths_ripple_but_not_through_a_wall()
    {
        // четыре точки в ряд, стена между второй и третьей: слева тёмная комната с рябью, справа яркая улица
        var grid = new ProbeGrid(Vector3.Zero, 4, 1, 1, 1);
        Probe[] probes = [Light(1), Light(3), Light(100), Light(100)];
        var open = (new Vector3(5), new Vector3(5));
        (Vector3, Vector3)[] room = [open, (new Vector3(.5f, 5, 5), new Vector3(5)), (new Vector3(5), new Vector3(.5f, 5, 5)), open];
        var smooth = ProbeDenoise.Smooth(grid, probes, new bool[4], room, 2);
        float a = smooth[0].R.W, b = smooth[1].R.W;
        Assert.True(MathF.Abs(a - b) < 1f, $"рябь осталась: {a} и {b}");          // было 1 и 3
        Assert.True(b < 3.01f && a > .99f, $"в комнату протекло: {b}");          // свет улицы (100) не пришёл
        Assert.Equal(100f, smooth[2].R.W, 3);
        var leaky = ProbeDenoise.Smooth(grid, probes, new bool[4], [open, open, open, open], 1);
        Assert.True(leaky[1].R.W > 20, "без стены тест не видит соседей");           // проверка самого теста
    }
}
