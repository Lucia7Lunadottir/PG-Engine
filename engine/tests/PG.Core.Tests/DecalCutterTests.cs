using System.Numerics;
using PG.Core.Meshes;
using Xunit;

namespace PG.Core.Tests;

/// <summary>Декаль сеткой: кусок поверхности под коробкой, развёртка сверху вниз.</summary>
public class DecalCutterTests
{
    /// <summary>Пол 10×10 из двух треугольников, на высоте 0; лицом вверх (по часовой, если смотреть сверху).</summary>
    private static DecalReceiver Floor() => new(
        [new(-5, 0, -5), new(5, 0, -5), new(5, 0, 5), new(-5, 0, 5)], [0, 1, 2, 0, 2, 3], Matrix4x4.Identity);

    /// <summary>Стена в плоскости X = 0, лицом к +X.</summary>
    private static DecalReceiver Wall() => new(
        [new(0, -5, -5), new(0, 5, -5), new(0, 5, 5), new(0, -5, 5)], [0, 2, 1, 0, 3, 2], Matrix4x4.Identity);

    private static Matrix4x4 Box(Vector3 size, Vector3 at) => Matrix4x4.CreateScale(size) * Matrix4x4.CreateTranslation(at);

    [Fact]
    public void FloorUnderTheBoxIsCutToItsSquare()
    {
        var mesh = DecalCutter.Cut(Box(new(2, 1, 2), new(1, 0, 0)), [Floor()])!;
        Assert.Equal(0, mesh.Min.X, 3);
        Assert.Equal(2, mesh.Max.X, 3);
        Assert.Equal(-1, mesh.Min.Z, 3);
        Assert.Equal(1, mesh.Max.Z, 3);
        Assert.All(mesh.Positions, point => Assert.Equal(.004f, point.Y, 4));          // чуть над полом
        Assert.All(mesh.Uvs, uv => Assert.InRange(uv.X, -1e-4f, 1.0001f));
        Assert.All(mesh.Normals, normal => Assert.Equal(1, normal.Y, 4));
        // площадь куска — ровно 2×2
        float area = 0;
        for (int i = 0; i < mesh.Indices.Length; i += 3)
            area += Vector3.Cross(mesh.Positions[mesh.Indices[i + 1]] - mesh.Positions[mesh.Indices[i]], mesh.Positions[mesh.Indices[i + 2]] - mesh.Positions[mesh.Indices[i]]).Length() / 2;
        Assert.Equal(4, area, 3);
    }

    [Fact]
    public void PictureTopFacesMinusZ()
    {
        var mesh = DecalCutter.Cut(Box(new(2, 1, 2), Vector3.Zero), [Floor()])!;
        int far = Array.FindIndex(mesh.Positions, point => point.Z < -.99f);
        Assert.Equal(0, mesh.Uvs[far].Y, 3);
    }

    [Fact]
    public void WallsAndFloorsOutsideAreLeftAlone()
    {
        Assert.Null(DecalCutter.Cut(Box(new(2, 1, 2), new(0, 0, 0)), [Wall()]));          // стена стоит поперёк — не красится
        Assert.Null(DecalCutter.Cut(Box(new(2, 1, 2), new(0, 3, 0)), [Floor()]));         // пол ниже коробки
        var tilted = Matrix4x4.CreateRotationZ(-MathF.PI / 2) * Box(new(2, 1, 2), Vector3.Zero);
        Assert.NotNull(DecalCutter.Cut(tilted, [Wall()]));                                   // декаль повёрнута «вниз» на стену (её −Y смотрит в −X) — красит её
    }

    [Fact]
    public void UndersideIsNotPainted()
    {
        var ceiling = new DecalReceiver([new(-5, 0, -5), new(5, 0, -5), new(5, 0, 5), new(-5, 0, 5)], [0, 2, 1, 0, 3, 2], Matrix4x4.Identity);
        Assert.Null(DecalCutter.Cut(Box(new(2, 1, 2), Vector3.Zero), [ceiling]));
        var mirrored = ceiling with { World = Matrix4x4.CreateScale(1, -1, 1) };             // перевёрнутый зеркально — снова лицом вверх
        Assert.NotNull(DecalCutter.Cut(Box(new(2, 1, 2), Vector3.Zero), [mirrored]));
    }
}
