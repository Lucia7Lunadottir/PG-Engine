using System.Numerics;

namespace PG.Core.Impostors;

/// <summary>Картинка для запекания: RGBA по 4 байта, цвет как на экране (sRGB).</summary>
public sealed record BakePicture(int Width, int Height, byte[] Rgba);

/// <summary>
/// Одна деталь модели для запекания: треугольники в осях модели и чем покрыта. Color — множитель цвета в линейном свете;
/// Cutout — дырки по прозрачности картинки ниже Cutoff (листва).
/// </summary>
public sealed record BakeSurface(Vector3[] Points, Vector3[] Normals, Vector2[] Uvs, int[] Indices, BakePicture? Picture, Vector3 Color, bool Cutout, float Cutoff);

/// <summary>
/// Атлас impostor: Frames × Frames снимков модели по Tile точек, с направлений октаэдра (Octahedron). Color — цвет и
/// прозрачность (sRGB), Normal — нормаль в осях снимка (вправо, вверх, на зрителя) · 0,5 + 0,5 и глубина в альфе.
/// Снимок вписан в круг радиуса Radius вокруг Center (оси модели).
/// </summary>
public sealed record ImpostorAtlas(int Frames, int Tile, byte[] Color, byte[] Normal, Vector3 Center, float Radius)
{
    public int Size => Frames * Tile;
}
