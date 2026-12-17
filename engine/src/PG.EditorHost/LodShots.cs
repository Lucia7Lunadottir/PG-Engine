using System.IO.Compression;
using PG.Core.Impostors;
using PG.Rendering.Assets;
using StbImageSharp;
using SVector2 = System.Numerics.Vector2;
using SVector3 = System.Numerics.Vector3;

namespace PG.EditorHost;

/// <summary>
/// Снимки уровней подробности модели — без окна и без видеокарты (программный рендер импостора):
/// <c>PG.EditorHost --lod-shots модель.glb папка [настройки.json]</c> → снимки уровней и строка «LODS {…}» (треугольники, пороги).
/// Его зовёт полоса уровней в «Свойствах» модели (Inspector/LodBar.cs, команда редактора lod_preview). Её 17.12: «LOD у деревьев кривые» — смотреть глазами, а не гадать.
/// Уровни строит тот же <see cref="MeshSimplifier.Levels"/>, что и движок при загрузке.
/// </summary>
public static class LodShots
{
    private const int Size = 256;

    /// <summary>
    /// settings — файл JSON с настройками модели (как «import» в её .meta; редактор кладёт туда и несохранённые правки); пусто —
    /// обычные. В stdout — строка «LODS {…}»: уровни (треугольники, снимок), пороги, импостор, «не рисовать ниже».
    /// </summary>
    public static int Run(string model, string folder, string settings = "")
    {
        var looks = settings.Length > 0 && File.Exists(settings)
            ? ModelSettings.Read(System.Text.Json.JsonDocument.Parse(File.ReadAllText(settings)).RootElement) : new ModelSettings();
        var file = SharpGLTF.Schema2.ModelRoot.Load(model);
        var scene = file.DefaultScene ?? file.LogicalScenes[0];
        var adjust = System.Numerics.Matrix4x4.CreateScale(looks.Scale) * System.Numerics.Matrix4x4.CreateFromQuaternion(looks.Rotation);
        var pieces = SharpGLTF.Schema2.Node.Flatten(scene)
            .SelectMany(n => (n.Mesh?.Primitives ?? []).Select((p, i) => (Shape: MeshShape.Read(p, n, null, adjust), Node: n.Name ?? "", Index: i, Material: p.Material)))
            .Where(p => p.Shape is not null).Select(p => new AuthoredLods.Piece(p.Shape!, p.Material, p.Node, p.Index)).ToList();
        if (pieces.Count == 0)
        {
            Console.Error.WriteLine($"{model}: no meshes");
            return 1;
        }
        bool own = AuthoredLods.Has(pieces);
        var parts = own || looks.Lod.HasParts                 // как в движке (ModelLoader): детали по уровням, без _LOD — упрощаются, если своих уровней нет
            ? [.. AuthoredLods.Groups(pieces, looks.Lod.HasParts ? looks.Lod.Parts : null).Select(g =>
              {
                  var simpler = own ? null : new[] { g.First.Shape.Indices }.Concat(Simpler(g.First.Shape, looks)).ToList();
                  var indices = g.Levels.Select((l, k) => l is null ? [] : AuthoredLods.Of(l.Node) is not null || simpler is null ? l.Shape.Indices : simpler[Math.Min(k, simpler.Count - 1)]).ToList();
                  return Part(g.First, indices, [.. g.Levels.Select(l => l?.Shape ?? g.First.Shape)]);
              })]
            : pieces.Select(p => Part(p, [p.Shape.Indices, .. Simpler(p.Shape, looks)], null)).ToList();
        Directory.CreateDirectory(folder);
        int most = parts.Max(p => p.Levels.Count);
        var (min, max) = Box(parts);
        var stamp = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(model + (settings.Length > 0 && File.Exists(settings) ? File.ReadAllText(settings) : ""))))[..12];
        var levels = new List<object>();
        for (int level = 0; level < most; level++)
        {
            var surfaces = parts.Select(p => p.Surface(Math.Min(level, p.Levels.Count - 1))).ToList();
            var picture = ImpostorBaker.Picture(surfaces, min, max, new SVector3(.35f, .2f, 1), new SVector3(.4f, .8f, .5f), Size);
            var path = Path.Combine(folder, $"{stamp}-lod{level}.png");
            Png(path, picture, Size, Size);
            levels.Add(new { triangles = surfaces.Sum(s => s.Indices.Length / 3), image = path });
        }
        var lod = looks.Lod;
        Console.WriteLine("LODS " + System.Text.Json.JsonSerializer.Serialize(new
        {
            levels, planned = lod.Planned, screens = lod.Edges, impostor = lod.Planned ? lod.Impostor : true, cull = lod.Cull,
        }));
        return 0;
    }

    private sealed record ShotPart(MeshShape Shape, BakePicture? Picture, bool Cutout, float Cutoff, List<int[]> Levels, List<MeshShape>? Own)
    {
        public BakeSurface Surface(int level) =>
            LodShots.Surface(Own is { } own ? own[level] : Shape, Levels[level], Picture, Cutout, Cutoff);
    }

    private static ShotPart Part(AuthoredLods.Piece p, List<int[]> levels, List<MeshShape>? own) =>
        new(p.Shape, Picture(p.Material), p.Material?.Alpha == SharpGLTF.Schema2.AlphaMode.MASK, p.Material?.AlphaCutoff ?? .5f, levels, own);

    /// <summary>Упрощённые уровни — тем же путём, что движок при загрузке (ModelLoader.Build).</summary>
    private static List<int[]> Simpler(MeshShape shape, ModelSettings looks) => looks.Lod.Planned
        ? MeshSimplifier.Shares(shape.Vertices, shape.Indices, looks.Lod.Triangles[1..])
        : MeshSimplifier.Levels(shape.Vertices, shape.Indices, looks.LodLevels, looks.LodQuality, crowd: true);

    private static (SVector3 Min, SVector3 Max) Box(List<ShotPart> parts)
    {
        var min = new SVector3(float.MaxValue);
        var max = new SVector3(float.MinValue);
        foreach (var p in parts)
            foreach (var shape in p.Own ?? [p.Shape])
                foreach (var v in shape.Vertices)
                    (min, max) = (SVector3.Min(min, Of(v.Position)), SVector3.Max(max, Of(v.Position)));
        return (min, max);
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
