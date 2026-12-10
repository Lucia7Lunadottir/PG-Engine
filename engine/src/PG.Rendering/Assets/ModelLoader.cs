using System.Numerics;
using PG.Rendering.Animation;
using SharpGLTF.Schema2;
using SharpGLTF.Validation;
using Stride.Graphics;
using Stride.Rendering;
using Buffer = Stride.Graphics.Buffer;
using Material = Stride.Rendering.Material;
using Mesh = Stride.Rendering.Mesh;
using Texture = Stride.Graphics.Texture;

namespace PG.Rendering.Assets;

/// <summary>Часть модели с одним материалом. Levels[0] — полная, дальше всё проще.</summary>
public sealed record ModelPart(Mesh[] Levels, Material Material, string MaterialName, ShapeBuffer? Shapes)
{
    /// <summary>Узел модели, откуда часть (у своих уровней — имя без _LOD0): материал объекта можно дать и по нему.</summary>
    public string Node { get; init; } = "";
}

/// <summary>Модель из файла: её части, габариты и позы, если у неё есть кости.</summary>
public sealed record LoadedModel(IReadOnlyList<ModelPart> Parts, Vector3 Min, Vector3 Max, PoseBank? Poses) : IDisposable
{
    /// <summary>Пороги LOD из настроек модели (LodScreens.cs).</summary>
    public LodScreens Lod { get; init; } = LodScreens.Auto;

    /// <summary>Картинки, которые лежали внутри файла модели.</summary>
    public IReadOnlyList<Texture> Textures { get; init; } = [];

    /// <summary>Вернуть видеопамять. Никто этой моделью больше не пользуется.</summary>
    public void Dispose()
    {
        foreach (var draw in Parts.SelectMany(p => p.Levels).Select(l => l.Draw))
        {
            foreach (var stream in draw.VertexBuffers) stream.Buffer.Dispose();
            draw.IndexBuffer.Buffer.Dispose();
        }
        foreach (var part in Parts) part.Shapes?.Buffer.Dispose();
        Poses?.Dispose();
    }

    public int LevelCount { get; } = Parts.Max(p => p.Levels.Length);

    /// <summary>Сколько треугольников на каждом уровне подробности.</summary>
    public int[] Triangles { get; } = Enumerable.Range(0, Parts.Max(p => p.Levels.Length))
        .Select(level => Parts.Sum(p => p.Levels[Math.Min(level, p.Levels.Length - 1)].Draw.DrawCount / 3)).ToArray();

    /// <summary>Названия фигур мимики, по порядку их номеров.</summary>
    public IReadOnlyList<string> Shapes { get; init; } = [];

    /// <summary>У модели есть кости или анимации. Нет — Animator двигает сам объект.</summary>
    public bool Moves { get; init; }

    /// <summary>Треугольники для физики и отражённого света; Ends — где в Indices кончается каждая деталь из Parts. Читаются из файла, только когда кому-то понадобятся.</summary>
    public Lazy<(Vector3[] Points, int[] Indices, int[] Ends)?> Solid { get; init; } = new(() => null);
}

/// <summary>Читает .glb и .gltf.</summary>
public sealed class ModelLoader(GraphicsDevice device, Materials materials)
{
    /// <summary>Анимация выводит модель за её коробку: иначе поднятая нога пропадала бы у края экрана.</summary>
    private const float Reach = 1.5f;

    public LoadedModel Load(string path, ModelSettings settings)
    {
        var file = Open(path);
        var scene = file.DefaultScene ?? file.LogicalScenes.FirstOrDefault() ?? throw new InvalidDataException("no scene in the model");
        var adjust = Matrix4x4.CreateScale(settings.Scale) * Matrix4x4.CreateFromQuaternion(settings.Rotation);
        var shapes = new List<AuthoredLods.Piece>();
        var rigReader = RigReader.For(scene);
        foreach (var node in SharpGLTF.Schema2.Node.Flatten(scene))
            for (int p = 0; p < (node.Mesh?.Primitives.Count ?? 0); p++)
                if (MeshShape.Read(node.Mesh!.Primitives[p], node, rigReader, adjust) is { } shape) shapes.Add(new(shape, node.Mesh.Primitives[p].Material, node.Name ?? "", p));
        if (shapes.Count == 0) throw new InvalidDataException("no triangles in the model");

        var rig = rigReader.Build(adjust);
        if (settings.Chains.Count > 0) rig.Map = PG.Core.Animation.RigMap.Guess(rig.Nodes, settings.Chains);       // её правки карты скелета
        var rest = rig.Rest();
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (var piece in shapes) piece.Shape.Measure(rest, ref min, ref max);
        var textures = new Dictionary<int, Texture?>();
        var made = new Dictionary<int, Material>();
        var names = shapes.SelectMany(s => s.Shape.Shapes.Keys).Distinct().ToArray();
        Material MaterialOf(AuthoredLods.Piece s)
        {
            int key = s.Material?.LogicalIndex ?? -1;
            if (!made.TryGetValue(key, out var material)) made[key] = material = Convert(s.Material, textures);
            return material;
        }
        // свои уровни в файле (узлы Ветки_LOD0, _LOD1… — как у моделей Unity): рисуются по очереди, а не все сразу, и движок их не упрощает
        var parts = AuthoredLods.Has(shapes)
            ? AuthoredLods.Groups(shapes).Select(g => new ModelPart([.. g.Levels.Select(l => Build(l.Shape, settings, min, max, simplify: false)[0])],
                  MaterialOf(g.Levels[0]), NameOf(g.Levels[0]), Upload(g.Levels[0].Shape, names)) { Node = g.Node }).ToList()
            : [.. shapes.Select(s => new ModelPart(Build(s.Shape, settings, min, max), MaterialOf(s), NameOf(s), Upload(s.Shape, names)) { Node = s.Node })];
        return new LoadedModel(parts, min, max, new PoseBank(device, rig)) { Lod = settings.Lod, Shapes = names, Textures = [.. textures.Values.OfType<Texture>()], Moves = RigReader.Moves(scene), Solid = new(() => ReadSolid(path, settings)) };
    }

    /// <summary>Куб, капсула и другие готовые формы — так же, как модель из файла: одинаковые рисуются одной пачкой.</summary>
    public LoadedModel Primitive(string name)
    {
        var (shape, half) = Primitives.Batched(name);
        Vector3 max = new(half.X, half.Y, half.Z), min = -max;
        var rig = new PG.Core.Animation.Rig([new PG.Core.Animation.RigNode(name, -1, Vector3.Zero, Quaternion.Identity, Vector3.One, false)], [new PG.Core.Animation.RigBone(0, Matrix4x4.Identity)], Matrix4x4.Identity);
        // у куба упрощать нечего, а круглым вдали столько граней ни к чему
        var settings = new ModelSettings { LodLevels = name is "Cube" or "Plane" ? 0 : 2 };
        var part = new ModelPart(Build(shape, settings, min, max), materials.Create(new MaterialLook()), name, null);
        return new LoadedModel([part], min, max, new PoseBank(device, rig)) { Solid = new(() => Primitives.Solid(name) is var (points, indices) ? (points, indices, [indices.Length]) : null) };
    }

    /// <summary>Открыть .glb или .gltf; соседние файлы (.bin, картинки) берутся оттуда же.</summary>
    internal static ModelRoot Open(string path)
    {
        if (!PG.Core.GameFiles.IsPacked(path)) return ModelRoot.Load(path, new ReadSettings { Validation = ValidationMode.TryFix });
        var folder = Path.GetDirectoryName(path)!;
        var reader = ReadContext.Create(name => new ArraySegment<byte>(PG.Core.GameFiles.ReadAllBytes(Path.Combine(folder, Uri.UnescapeDataString(name)))));
        reader.Validation = ValidationMode.TryFix;
        return reader.ReadSchema2(Path.GetFileName(path));
    }

    private static (Vector3[], int[], int[])? ReadSolid(string path, ModelSettings settings)
    {
        try
        {
            var file = Open(path);
            var scene = file.DefaultScene ?? file.LogicalScenes[0];
            var adjust = Matrix4x4.CreateScale(settings.Scale) * Matrix4x4.CreateFromQuaternion(settings.Rotation);
            var reader = RigReader.For(scene);
            var pieces = SharpGLTF.Schema2.Node.Flatten(scene).SelectMany(n => (n.Mesh?.Primitives ?? []).Select((p, i) => (Shape: MeshShape.Read(p, n, reader, adjust), Node: n.Name ?? "", Index: i)))
                .Where(p => p.Shape is not null).Select(p => new AuthoredLods.Piece(p.Shape!, null, p.Node, p.Index)).ToList();
            // те же части и в том же порядке, что у картинки; у своих уровней — только самый подробный
            var shapes = AuthoredLods.Has(pieces) ? AuthoredLods.Groups(pieces).Select(g => g.Levels[0].Shape).ToList() : pieces.Select(p => p.Shape).ToList();
            var rest = reader.Build(adjust).Rest();
            var (points, indices, ends) = (new List<Vector3>(), new List<int>(), new List<int>());
            foreach (var shape in shapes)
            {
                indices.AddRange(shape.Indices.Select(i => i + points.Count));
                points.AddRange(shape.Placed(rest));
                ends.Add(indices.Count);
            }
            return (points.ToArray(), indices.ToArray(), ends.ToArray());
        }
        catch (Exception e)         // файл успели убрать: останется коробка
        {
            Console.Error.WriteLine($"collider {path}: {e.Message}");
            return null;
        }
    }

    /// <summary>Фигуры всех деталей пронумерованы одинаково; где у детали фигуры нет, там нули.</summary>
    private ShapeBuffer? Upload(MeshShape shape, string[] names)
    {
        if (shape.Shapes.Count == 0 || shape.Skin is null) return null;
        int count = shape.Vertices.Length;
        var rows = new Vector4[names.Length * count * 2];
        for (int n = 0; n < names.Length; n++)
            if (shape.Shapes.TryGetValue(names[n], out var deltas))
                for (int i = 0; i < count; i++)
                    (rows[(n * count + i) * 2], rows[(n * count + i) * 2 + 1]) = (new(deltas[i].Position, 0), new(deltas[i].Normal, 0));
        return new ShapeBuffer(Buffer.Structured.New(device, rows), count, names);
    }

    private static string NameOf(AuthoredLods.Piece s) => s.Material?.Name ?? $"Material {(s.Material?.LogicalIndex ?? -1) + 1}";

    private Mesh[] Build(MeshShape shape, ModelSettings settings, Vector3 min, Vector3 max, bool simplify = true)
    {
        Vector3 low = new(float.MaxValue), high = new(float.MinValue);
        if (shape.Skin is null) shape.Measure(null, ref low, ref high);
        else (low, high) = ((min + max) / 2 - (max - min) / 2 * Reach, (min + max) / 2 + (max - min) / 2 * Reach);
        var box = new Stride.Core.Mathematics.BoundingBox(new(low.X, low.Y, low.Z), new(high.X, high.Y, high.Z));
        var streams = new List<VertexBufferBinding> { new(Buffer.Vertex.New(device, shape.Vertices), VertexPositionNormalTexture.Layout, shape.Vertices.Length) };
        if (shape.Skin is { } skin) streams.Add(new(Buffer.Vertex.New(device, skin), SkinVertex.Layout, skin.Length));
        var simpler = simplify ? MeshSimplifier.Levels(shape.Vertices, shape.Indices, settings.LodLevels, settings.LodQuality, crowd: true) : [];
        return simpler.Prepend(shape.Indices).Select(level =>
        {
            var mesh = new Mesh
            {
                Draw = new MeshDraw
                {
                    PrimitiveType = Stride.Graphics.PrimitiveType.TriangleList,
                    VertexBuffers = streams.ToArray(),
                    IndexBuffer = new IndexBufferBinding(Buffer.Index.New(device, level), true, level.Length),
                    DrawCount = level.Length,
                },
                BoundingBox = box,
                BoundingSphere = Stride.Core.Mathematics.BoundingSphere.FromBox(box),
            };
            if (shape.Skin is not null) UseSkin(mesh);
            return mesh;
        }).ToArray();
    }

    /// <summary>Для Stride кость одна — сам объект. Настоящие кости знает наш шейдер.</summary>
    internal static void UseSkin(Mesh mesh)
    {
        mesh.Skinning = new MeshSkinningDefinition
        {
            Bones = [new MeshBoneDefinition { NodeIndex = 0, LinkToMeshMatrix = Stride.Core.Mathematics.Matrix.Identity }],
        };
        mesh.Parameters.Set(Stride.Rendering.Materials.MaterialKeys.HasSkinningPosition, true);
        mesh.Parameters.Set(Stride.Rendering.Materials.MaterialKeys.HasSkinningNormal, true);
    }

    private Material Convert(SharpGLTF.Schema2.Material? source, Dictionary<int, Texture?> textures)
    {
        var look = new MaterialLook();
        if (source?.FindChannel("BaseColor") is { } color)
        {
            look = look with { Color = new(color.Color.X, color.Color.Y, color.Color.Z), Opacity = source.Alpha == AlphaMode.BLEND ? color.Color.W : 1f };
            if (color.Texture?.PrimaryImage is { } image) look = look with { Texture = Read(image, textures) };
        }
        if (source?.FindChannel("MetallicRoughness") is { } metal)
            look = look with { Metallic = metal.GetFactor("MetallicFactor"), Roughness = metal.GetFactor("RoughnessFactor") };
        if (source?.FindChannel("Emissive") is { } glow)
            look = look with { Emission = new(glow.Color.X, glow.Color.Y, glow.Color.Z), EmissionPower = 1f };
        return materials.Create(look);
    }

    private Texture? Read(SharpGLTF.Schema2.Image image, Dictionary<int, Texture?> textures)
    {
        if (textures.TryGetValue(image.LogicalIndex, out var known)) return known;
        try
        {
            return textures[image.LogicalIndex] = TextureLoader.Load(device, image.Content.Content.Span);
        }
        catch (Exception e)     // модель без одной картинки лучше, чем никакой
        {
            Console.Error.WriteLine($"model texture: {e.Message}");
            return textures[image.LogicalIndex] = null;
        }
    }
}
