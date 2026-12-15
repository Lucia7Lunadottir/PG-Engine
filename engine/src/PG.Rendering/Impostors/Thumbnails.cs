using System.Numerics;
using PG.Core.Impostors;
using PG.Rendering.Assets;

namespace PG.Rendering.Impostors;

/// <summary>
/// Превью моделей и префабов для «Проекта» (её 16.12): тот же рисовальщик на процессоре, что запекает дальние деревья
/// (<see cref="ImpostorBaker.Picture"/>), — один кадр спереди-справа-сверху, простой свет, прозрачный фон.
/// Звать из потока рисования: картинки материалов читаются здесь.
/// </summary>
public static class Thumbnails
{
    /// <summary>Откуда смотрим (от модели к зрителю) и откуда свет.</summary>
    private static readonly Vector3 Toward = new(.7f, .55f, 1), Light = new(.5f, 1, .8f);

    /// <summary>Одна модель с материалами частей (null — материал из модели) на своём месте.</summary>
    public sealed record Piece(LoadedModel File, MaterialLook?[] Looks, Matrix4x4 Place);

    /// <summary>RGBA size × size; null — рисовать нечего (у моделей нет треугольников).</summary>
    public static byte[]? Picture(IReadOnlyList<Piece> pieces, int size)
    {
        var surfaces = new List<BakeSurface>();
        var (min, max) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        foreach (var piece in pieces)
        {
            var shapes = piece.File.Surfaces.Value;
            if (shapes.Count != piece.File.Parts.Count) continue;
            foreach (var look in ImpostorJob.Surfaces(piece.File, piece.Looks))
            {
                var shape = shapes[look.Part];
                var points = shape.Points.Select(p => Vector3.Transform(p, piece.Place)).ToArray();
                foreach (var p in points) (min, max) = (Vector3.Min(min, p), Vector3.Max(max, p));
                surfaces.Add(new BakeSurface(points, ImpostorJob.Normals(points, shape.Indices), shape.Uvs, shape.Indices, look.Picture, look.Color, look.Cutout, look.Cutoff));
            }
        }
        return surfaces.Count == 0 ? null : ImpostorBaker.Picture(surfaces, min, max, Toward, Light, size);
    }
}
