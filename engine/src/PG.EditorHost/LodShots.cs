using System.IO.Compression;
using PG.Core.Impostors;
using PG.Rendering.Assets;
using StbImageSharp;
using SVector2 = System.Numerics.Vector2;
using SVector3 = System.Numerics.Vector3;

namespace PG.EditorHost;

/// <summary>
/// Снимки уровней подробности модели — без окна и без видеокарты (программный рендер импостора):
/// <c>PG.EditorHost --lod-shots модель.glb папка [уровней] [качество]</c> → <c>lod0.png</c>, <c>lod1.png</c>… сбоку и сверху,
/// и в журнал — сколько треугольников на каждом. Её 17.12: «LOD у деревьев кривые» — смотреть глазами, а не гадать.
/// Уровни строит тот же <see cref="MeshSimplifier.Levels"/>, что и движок при загрузке.
/// </summary>
public static class LodShots
{
    private const int Size = 512;

    public static int Run(string model, string folder, int levels = 3, float quality = .5f)
    {
        var file = SharpGLTF.Schema2.ModelRoot.Load(model);
        var scene = file.DefaultScene ?? file.LogicalScenes[0];
        var parts = new List<(MeshShape Shape, BakePicture? Picture, bool Cutout, float Cutoff, List<int[]> Levels)>();
        foreach (var node in SharpGLTF.Schema2.Node.Flatten(scene))
            foreach (var primitive in node.Mesh?.Primitives ?? [])
                if (MeshShape.Read(primitive, node, null, System.Numerics.Matrix4x4.Identity) is { } shape)
                {
                    var material = primitive.Material;
                    var levelsOf = MeshSimplifier.Levels(shape.Vertices, shape.Indices, levels, quality, crowd: true);
                    parts.Add((shape, Picture(material), material?.Alpha == SharpGLTF.Schema2.AlphaMode.MASK, material?.AlphaCutoff ?? .5f,
                               [shape.Indices, .. levelsOf]));
                }
        if (parts.Count == 0)
        {
            Console.Error.WriteLine($"{model}: no meshes");
            return 1;
        }
        Directory.CreateDirectory(folder);
        int most = parts.Max(p => p.Levels.Count);
        var min = new SVector3(float.MaxValue);
        var max = new SVector3(float.MinValue);
        foreach (var p in parts)
            foreach (var v in p.Shape.Vertices)
                (min, max) = (SVector3.Min(min, Of(v.Position)), SVector3.Max(max, Of(v.Position)));
        for (int level = 0; level < most; level++)
        {
            var surfaces = parts.Select(p => Surface(p.Shape, p.Levels[Math.Min(level, p.Levels.Count - 1)], p.Picture, p.Cutout, p.Cutoff)).ToList();
            int triangles = surfaces.Sum(s => s.Indices.Length / 3);
            var side = ImpostorBaker.Picture(surfaces, min, max, new SVector3(0, .25f, 1), new SVector3(.4f, .8f, .5f), Size);
            var top = ImpostorBaker.Picture(surfaces, min, max, new SVector3(0, 1, .05f), new SVector3(.4f, .8f, .5f), Size);
            Png(Path.Combine(folder, $"lod{level}.png"), Beside(side, top), Size * 2, Size);
            Console.WriteLine($"lod{level}: {triangles} triangles");
        }
        return 0;
    }

    private static BakeSurface Surface(MeshShape shape, int[] indices, BakePicture? picture, bool cutout, float cutoff) =>
        new([.. shape.Vertices.Select(v => Of(v.Position))], [.. shape.Vertices.Select(v => Of(v.Normal))],
            [.. shape.Vertices.Select(v => new SVector2(v.TextureCoordinate.X, v.TextureCoordinate.Y))], indices, picture, SVector3.One, cutout, cutoff);

    private static SVector3 Of(Stride.Core.Mathematics.Vector3 v) => new(v.X, v.Y, v.Z);

    private static BakePicture? Picture(SharpGLTF.Schema2.Material? material)
    {
        var bytes = material?.FindChannel("BaseColor")?.Texture?.PrimaryImage?.Content.Content.ToArray();
        if (bytes is null) return null;
        var image = ImageResult.FromMemory(bytes, ColorComponents.RedGreenBlueAlpha);
        return new BakePicture(image.Width, image.Height, image.Data);
    }

    private static byte[] Beside(byte[] left, byte[] right)
    {
        var all = new byte[Size * 2 * Size * 4];
        for (int y = 0; y < Size; y++)
        {
            Buffer.BlockCopy(left, y * Size * 4, all, y * Size * 8, Size * 4);
            Buffer.BlockCopy(right, y * Size * 4, all, y * Size * 8 + Size * 4, Size * 4);
        }
        return all;
    }

    /// <summary>RGBA → PNG: заголовок, строки со своим фильтром 0, сжатие zlib, контрольные суммы.</summary>
    private static void Png(string path, byte[] rgba, int width, int height)
    {
        using var file = File.Create(path);
        file.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var head = new byte[13];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(head, width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(head.AsSpan(4), height);
        (head[8], head[9]) = (8, 6);
        Chunk(file, "IHDR", head);
        using var packed = new MemoryStream();
        using (var z = new ZLibStream(packed, CompressionLevel.Fastest, true))
            for (int y = 0; y < height; y++)
            {
                z.WriteByte(0);
                z.Write(rgba, y * width * 4, width * 4);
            }
        Chunk(file, "IDAT", packed.ToArray());
        Chunk(file, "IEND", []);
    }

    private static void Chunk(Stream to, string type, byte[] data)
    {
        Span<byte> number = stackalloc byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        to.Write(number);
        var named = System.Text.Encoding.ASCII.GetBytes(type).Concat(data).ToArray();
        to.Write(named);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(number, System.IO.Hashing.Crc32.HashToUInt32(named));
        to.Write(number);
    }
}
