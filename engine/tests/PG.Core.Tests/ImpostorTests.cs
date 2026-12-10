using System.Numerics;
using PG.Core.Impostors;
using Xunit;

namespace PG.Core.Tests;

/// <summary>Impostor: октаэдр и запекание на процессоре (её 08.12: «Impostors в движке сразу, по умолчанию»).</summary>
public sealed class ImpostorTests
{
    [Fact]
    public void OctahedronGoesThereAndBack()
    {
        var random = new Random(3);
        for (int i = 0; i < 500; i++)
        {
            var d = Vector3.Normalize(new Vector3(random.NextSingle() * 2 - 1, random.NextSingle() * 2 - 1, random.NextSingle() * 2 - 1));
            var back = Octahedron.Decode(Octahedron.Encode(d));
            Assert.True(Vector3.Distance(d, back) < 1e-4f, $"{d} → {back}");
        }
        Assert.True(Vector3.Distance(Octahedron.FrameDirection(1, 1, 3), Vector3.UnitY) < 1e-5f);      // середина — сверху
        Assert.True(Octahedron.FrameDirection(0, 0, 3).Y < -.99f);                                       // угол — снизу
    }

    private static BakeSurface Cube(BakePicture? picture = null, bool cutout = false)
    {
        Vector3[] p = [new(-1, 1, -1), new(1, 1, -1), new(1, 1, 1), new(-1, 1, 1)];             // верхняя грань — её и видно сверху
        return new BakeSurface(p, [.. p.Select(_ => Vector3.UnitY)], [new(0, 0), new(1, 0), new(1, 1), new(0, 1)], [0, 1, 2, 0, 2, 3], picture, new Vector3(1, 0, 0), cutout, .5f);
    }

    private static byte[] At(byte[] image, int size, int x, int y) => image[((y * size + x) * 4)..((y * size + x) * 4 + 4)];

    [Fact]
    public void TopFrameShowsTheColourAndANormalTowardsTheViewer()
    {
        var atlas = ImpostorBaker.Bake([Cube()], new Vector3(-1, -1, -1), new Vector3(1, 1, 1), frames: 3, tile: 32);
        int middle = 32 + 16;                                                    // кадр (1, 1), его середина
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, At(atlas.Color, atlas.Size, middle, middle));
        var n = At(atlas.Normal, atlas.Size, middle, middle);
        Assert.InRange(n[2], 250, 255);                                         // нормаль — на зрителя
        Assert.Equal(0, At(atlas.Color, atlas.Size, 32 + 1, 32 + 1)[3]);          // за краем грани — пусто (грань — 58 % ширины)
    }

    [Fact]
    public void CutoutLeavesHolesWhereThePictureIsClear()
    {
        var half = new BakePicture(2, 1, [255, 255, 255, 0, 255, 255, 255, 255]);   // левая половина прозрачная
        var atlas = ImpostorBaker.Bake([Cube(half, cutout: true)], new Vector3(-1, -1, -1), new Vector3(1, 1, 1), frames: 3, tile: 32);
        int y = 32 + 16;
        Assert.Equal(0, At(atlas.Color, atlas.Size, 32 + 11, y)[3]);              // левая часть грани — дыра
        Assert.Equal(255, At(atlas.Color, atlas.Size, 32 + 21, y)[3]);
        Assert.NotEqual(0, At(atlas.Color, atlas.Size, 32 + 14, y)[0]);          // у края дыры цвет соседский, а не чёрный
    }
}
