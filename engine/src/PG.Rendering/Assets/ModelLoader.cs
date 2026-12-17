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

    /// <summary>Каким был материал из файла: по нему запекается impostor, если у объекта своего материала нет.</summary>
    public MaterialLook Look { get; init; } = new();

    /// <summary>
    /// Постоянный ключ слота: «#2» — материал №2 в файле модели (как fileID в Unity: имена в модели могут повторяться).
    /// У детали без материала — имя её узла. Так слот записан в MeshRenderer.Materials и в настройках модели.
    /// </summary>
    public string Slot { get; init; } = "";
}

/// <summary>Модель из файла: её части, габариты и позы, если у неё есть кости.</summary>
public sealed record LoadedModel(IReadOnlyList<ModelPart> Parts, Vector3 Min, Vector3 Max, PoseBank? Poses) : IDisposable
{
    /// <summary>Имя файла модели: так её зовут в профайлере.</summary>
    public string Name { get; init; } = "";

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

    /// <summary>Детали в позе покоя, с развёрткой: из них запекается impostor. Читаются из файла, только когда понадобятся.</summary>
    public Lazy<IReadOnlyList<(System.Numerics.Vector3[] Points, System.Numerics.Vector2[] Uvs, int[] Indices)>> Surfaces { get; init; } = new(() => []);

    /// <summary>Треугольники для физики и отражённого света; Ends — где в Indices кончается каждая деталь из Parts. Читаются из файла, только когда кому-то понадобятся.</summary>
    public Lazy<(Vector3[] Points, int[] Indices, int[] Ends)?> Solid { get; init; } = new(() => null);

    /// <summary>Детали с костями (вершины, к каким костям, треугольники): с них рождаются частицы Shape = Mesh, в любой позе. Читаются из файла, когда понадобятся.</summary>
    public Lazy<IReadOnlyList<MeshShape>> Pieces { get; init; } = new(() => []);
}

/// <summary>Читает .glb и .gltf.</summary>
public sealed class ModelLoader(GraphicsDevice device, Materials materials)
{
    /// <summary>Анимация выводит модель за её коробку: иначе поднятая нога пропадала бы у края экрана.</summary>
    private const float Reach = 1.5f;
    public LoadedModel Load(string path, ModelSettings settings)
    {
        using var timed = LoadTimes.Models();
        var file = Open(path);
        var scene = file.DefaultScene ?? file.LogicalScenes.FirstOrDefault() ?? throw new InvalidDataException("no scene in the model");
        var adjust = Matrix4x4.CreateScale(settings.Scale) * Matrix4x4.CreateFromQuaternion(settings.Rotation);
        var shapes = new List<AuthoredLods.Piece>();
        var rigReader = RigReader.For(scene);
        foreach (var node in SharpGLTF.Schema2.Node.Flatten(scene))
            for (int p = 0; p < (node.Mesh?.Primitives.Count ?? 0); p++)
                if (MeshShape.Read(node.Mesh!.Primitives[p], node, rigReader, adjust) is { } shape)
                    shapes.Add(new(shape, node.Mesh.Primitives[p].Material, node.Name ?? "", p));
        if (shapes.Count == 0) throw new InvalidDataException("no triangles in the model");

        var rig = rigReader.Build(adjust);
        if (settings.Chains.Count > 0) rig.Map = PG.Core.Animation.RigMap.Guess(rig.Nodes, settings.Chains);       // её правки карты скелета
        var rest = rig.Rest();
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (var piece in shapes) piece.Shape.Measure(rest, ref min, ref max);
        var textures = new Dictionary<int, Texture?>();
        var made = new Dictionary<int, (Material Material, MaterialLook Look)>();
        var names = shapes.SelectMany(s => s.Shape.Shapes.Keys).Distinct().ToArray();
        Material MaterialOf(AuthoredLods.Piece s) => Made(s).Material;
        MaterialLook LookOf(AuthoredLods.Piece s) => Made(s).Look;
        (Material Material, MaterialLook Look) Made(AuthoredLods.Piece s)
        {
            int key = s.Material?.LogicalIndex ?? -1;
            if (!made.TryGetValue(key, out var found)) made[key] = found = Convert(s.Material, textures);
            return found;
        }
        bool own = AuthoredLods.Has(shapes);            // детали без _LOD: у модели со своими уровнями — как есть, иначе упрощаются
        var levels = new Dictionary<AuthoredLods.Piece, Mesh[]>();     // упрощённые уровни детали строятся один раз на все уровни модели
        Mesh At(AuthoredLods.Piece p, int k) => (levels.TryGetValue(p, out var m) ? m : levels[p] = Build(p.Shape, settings, min, max, simplify: !own))[Math.Min(k, levels[p].Length - 1)];
        var parts = own || settings.Lod.HasParts
            ? AuthoredLods.Groups(shapes, settings.Lod.HasParts ? settings.Lod.Parts : null).Select(g => new ModelPart(AuthoredLods.Meshes(g, (l, k) => At(l, AuthoredLods.Of(l.Node) is null ? k : 0)),
                  MaterialOf(g.First), NameOf(g.First), Upload(g.First.Shape, names)) { Node = g.Node, Look = LookOf(g.First), Slot = SlotOf(g.First, g.Node) }).ToList()
            : [.. shapes.Select(s => new ModelPart(Build(s.Shape, settings, min, max), MaterialOf(s), NameOf(s), Upload(s.Shape, names)) { Node = s.Node, Look = LookOf(s), Slot = SlotOf(s, s.Node) })];
        return new LoadedModel(parts, min, max, new PoseBank(device, rig)) { Name = Path.GetFileNameWithoutExtension(path), Lod = settings.Lod, Shapes = names, Textures = [.. textures.Values.OfType<Texture>()], Moves = RigReader.Moves(scene), Solid = new(() => ReadSolid(path, settings)),
                 Surfaces = new(() => ReadSurfaces(path, settings)), Pieces = new(() => ReadPieces(path, settings).Shapes) };
    }

    /// <summary>Куб, капсула и другие готовые формы — так же, как модель из файла: одинаковые рисуются одной пачкой.</summary>
    public LoadedModel Primitive(string name)
    {
        var (shape, half) = Primitives.Batched(name);
        shape = shape.OnOneBone();
        Vector3 max = new(half.X, half.Y, half.Z), min = -max;
        var rig = new PG.Core.Animation.Rig([new PG.Core.Animation.RigNode(name, -1, Vector3.Zero, Quaternion.Identity, Vector3.One, false)], [new PG.Core.Animation.RigBone(0, Matrix4x4.Identity)], Matrix4x4.Identity);
        // у куба упрощать нечего, а круглым вдали столько граней ни к чему
        var settings = new ModelSettings { LodLevels = name is "Cube" or "Plane" ? 0 : 2 };
        var part = new ModelPart(Build(shape, settings, min, max), materials.Create(new MaterialLook()), name, null);
        return new LoadedModel([part], min, max, new PoseBank(device, rig)) { Name = name, Solid = new(() => Primitives.Solid(name) is var (points, indices) ? (points, indices, [indices.Length]) : null),
            Pieces = new(() => [shape]) };
    }

    /// <summary>Меш из кода игры (MeshData) — тем же путём, что готовые формы: рисуется пачкой, по нему же считает физика.</summary>
    public LoadedModel Runtime(string name, PG.Core.Meshes.RuntimeMesh mesh)
    {
        var vertices = new Stride.Graphics.VertexPositionNormalTexture[mesh.Positions.Length];
        for (int i = 0; i < vertices.Length; i++)
        {
            var (p, n, uv) = (mesh.Positions[i], mesh.Normals[i], mesh.Uvs[i]);
            vertices[i] = new(new(p.X, p.Y, p.Z), new(n.X, n.Y, n.Z), new(uv.X, uv.Y));
        }
        var shape = MeshShape.Of(vertices, mesh.Indices).OnOneBone();
        var rig = new PG.Core.Animation.Rig([new PG.Core.Animation.RigNode(name, -1, Vector3.Zero, Quaternion.Identity, Vector3.One, false)], [new PG.Core.Animation.RigBone(0, Matrix4x4.Identity)], Matrix4x4.Identity);
        var settings = new ModelSettings { LodLevels = 0 };         // форму задал код: упрощать её движок не берётся
        var part = new ModelPart(Build(shape, settings, mesh.Min, mesh.Max), materials.Create(new MaterialLook()), name, null);
        return new LoadedModel([part], mesh.Min, mesh.Max, new PoseBank(device, rig)) { Name = name,
            Solid = new(() => (mesh.Positions, mesh.Indices, [mesh.Indices.Length])), Pieces = new(() => [shape]) };
    }

    /// <summary>Открыть .glb или .gltf; соседние файлы (.bin, картинки) берутся оттуда же.</summary>
    internal static ModelRoot Open(string path)
    {
        if (!PG.Core.GameFiles.IsPacked(path))
            return ModelRoot.Load(path, new ReadSettings { Validation = ValidationMode.TryFix });
        var folder = Path.GetDirectoryName(path)!;
        var reader = ReadContext.Create(name => new ArraySegment<byte>(PG.Core.GameFiles.ReadAllBytes(Path.Combine(folder, Uri.UnescapeDataString(name)))));
        reader.Validation = ValidationMode.TryFix;
        return reader.ReadSchema2(Path.GetFileName(path));
    }

    /// <summary>Детали модели из файла, как у картинки: те же части и в том же порядке; у своих уровней — только самый подробный. И поза покоя.</summary>
    private static (List<MeshShape> Shapes, Matrix4x4[] Pose) ReadPieces(string path, ModelSettings settings)
    {
        var file = Open(path);
        var scene = file.DefaultScene ?? file.LogicalScenes[0];
        var adjust = Matrix4x4.CreateScale(settings.Scale) * Matrix4x4.CreateFromQuaternion(settings.Rotation);
        var reader = RigReader.For(scene);
        var pieces = SharpGLTF.Schema2.Node.Flatten(scene).SelectMany(n => (n.Mesh?.Primitives ?? []).Select((p, i) => (Shape: MeshShape.Read(p, n, reader, adjust), Node: n.Name ?? "", Index: i)))
            .Where(p => p.Shape is not null).Select(p => new AuthoredLods.Piece(p.Shape!, null, p.Node, p.Index)).ToList();
        var shapes = AuthoredLods.Fullest(pieces, settings.Lod);
        return (shapes, reader.Build(adjust).Rest());
    }

    private static (Vector3[], int[], int[])? ReadSolid(string path, ModelSettings settings)
    {
        try
        {
            var (shapes, rest) = ReadPieces(path, settings);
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

    private static IReadOnlyList<(Vector3[], Vector2[], int[])> ReadSurfaces(string path, ModelSettings settings)
    {
        try
        {
            var (shapes, rest) = ReadPieces(path, settings);
            return [.. shapes.Select(shape => (shape.Placed(rest).ToArray(), shape.Vertices.Select(v => new Vector2(v.TextureCoordinate.X, v.TextureCoordinate.Y)).ToArray(), shape.Indices))];
        }
        catch (Exception e)         // файл успели убрать: impostor не запечётся, дерево вдали просто проще
        {
            Console.Error.WriteLine($"impostor {path}: {e.Message}");
            return [];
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

    /// <summary>Ключ слота: номер материала в файле, у детали без материала — её узел.</summary>
    private static string SlotOf(AuthoredLods.Piece s, string node) => s.Material is { } material ? $"#{material.LogicalIndex}" : node;
    private static string NameOf(AuthoredLods.Piece s) => s.Material?.Name ?? $"Material {(s.Material?.LogicalIndex ?? -1) + 1}";

    private Mesh[] Build(MeshShape shape, ModelSettings settings, Vector3 min, Vector3 max, bool simplify = true)
    {
        Vector3 low = new(float.MaxValue), high = new(float.MinValue);
        if (shape.Skin is null) shape.Measure(null, ref low, ref high);
        else (low, high) = ((min + max) / 2 - (max - min) / 2 * Reach, (min + max) / 2 + (max - min) / 2 * Reach);
        var box = new Stride.Core.Mathematics.BoundingBox(new(low.X, low.Y, low.Z), new(high.X, high.Y, high.Z));
        var streams = new List<VertexBufferBinding> { new(Buffer.Vertex.New(device, shape.Vertices), VertexPositionNormalTexture.Layout, shape.Vertices.Length) };
        if (shape.Skin is { } skin)
            streams.Add(new(Buffer.Vertex.New(device, skin), SkinVertex.Layout, skin.Length));
        using var timed = LoadTimes.Simplify();
        var simpler = !simplify ? [] : settings.Lod.Planned ? MeshSimplifier.Shares(shape.Vertices, shape.Indices, settings.Lod.Triangles[1..])
            : MeshSimplifier.Levels(shape.Vertices, shape.Indices, settings.LodLevels, settings.LodQuality, crowd: true);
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

    private (Material, MaterialLook) Convert(SharpGLTF.Schema2.Material? source, Dictionary<int, Texture?> textures)
    {
        var look = new MaterialLook();
        if (source?.FindChannel("BaseColor") is { } color)
        {
            look = look with { Color = new(color.Color.X, color.Color.Y, color.Color.Z), Opacity = source.Alpha == AlphaMode.BLEND ? color.Color.W : 1f };
            if (color.Texture?.PrimaryImage is { } image)
                look = look with { Texture = Read(image, textures) };
        }
        if (source?.FindChannel("MetallicRoughness") is { } metal)
            look = look with { Metallic = metal.GetFactor("MetallicFactor"), Roughness = metal.GetFactor("RoughnessFactor") };
        if (source?.FindChannel("Emissive") is { } glow)
            look = look with { Emission = new(glow.Color.X, glow.Color.Y, glow.Color.Z), EmissionPower = 1f };
        return (materials.Create(look), look);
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
