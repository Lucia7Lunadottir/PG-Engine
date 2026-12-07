using System.Numerics;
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
public sealed record ModelPart(Mesh[] Levels, Material Material, string MaterialName);

/// <summary>Модель из файла: её части и габариты.</summary>
public sealed record LoadedModel(IReadOnlyList<ModelPart> Parts, Vector3 Min, Vector3 Max)
{
    public int LevelCount => Parts.Max(p => p.Levels.Length);
}

/// <summary>Читает .glb и .gltf. Скелет и анимации пока пропускает: модель стоит в исходной позе.</summary>
public sealed class ModelLoader(GraphicsDevice device, Materials materials)
{
    public LoadedModel Load(string path, ModelSettings settings)
    {
        var file = ModelRoot.Load(path, new ReadSettings { Validation = ValidationMode.TryFix });
        var scene = file.DefaultScene ?? file.LogicalScenes.FirstOrDefault() ?? throw new InvalidDataException("no scene in the model");
        var textures = new Dictionary<int, Texture?>();
        var made = new Dictionary<int, Material>();
        var parts = new List<ModelPart>();
        var adjust = Matrix4x4.CreateScale(settings.Scale) * Matrix4x4.CreateFromQuaternion(settings.Rotation);
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (var node in SharpGLTF.Schema2.Node.Flatten(scene))
        {
            if (node.Mesh is null) continue;
            foreach (var primitive in node.Mesh.Primitives)
            {
                if (Build(primitive, node.WorldMatrix * adjust, settings, ref min, ref max) is not { } levels) continue;
                int key = primitive.Material?.LogicalIndex ?? -1;
                if (!made.TryGetValue(key, out var material)) made[key] = material = Convert(primitive.Material, textures);
                parts.Add(new ModelPart(levels, material, primitive.Material?.Name ?? $"Material {key + 1}"));
            }
        }
        if (parts.Count == 0) throw new InvalidDataException("no triangles in the model");
        return new LoadedModel(parts, min, max);
    }

    private Mesh[]? Build(MeshPrimitive primitive, Matrix4x4 world, ModelSettings settings, ref Vector3 min, ref Vector3 max)
    {
        var positions = primitive.GetVertexAccessor("POSITION")?.AsVector3Array();
        var triangles = primitive.GetTriangleIndices().ToArray();
        if (positions is null || triangles.Length == 0) return null;
        var normals = primitive.GetVertexAccessor("NORMAL")?.AsVector3Array();
        var uvs = primitive.GetVertexAccessor("TEXCOORD_0")?.AsVector2Array();
        Matrix4x4.Invert(world, out var inverse);
        var turn = Matrix4x4.Transpose(inverse);

        var vertices = new VertexPositionNormalTexture[positions.Count];
        Vector3 low = new(float.MaxValue), high = new(float.MinValue);
        for (int i = 0; i < vertices.Length; i++)
        {
            var p = Vector3.Transform(positions[i], world);
            var n = normals is null ? Vector3.UnitY : Vector3.Normalize(Vector3.TransformNormal(normals[i], turn));
            var uv = uvs is null ? Vector2.Zero : uvs[i];
            vertices[i] = new VertexPositionNormalTexture(new(p.X, p.Y, p.Z), new(n.X, n.Y, n.Z), new(uv.X, uv.Y));
            low = Vector3.Min(low, p);
            high = Vector3.Max(high, p);
        }
        min = Vector3.Min(min, low);
        max = Vector3.Max(max, high);

        // в glTF лицевая сторона против часовой стрелки, в Stride — по часовой; зеркальный размер переворачивает ещё раз
        bool mirrored = world.GetDeterminant() < 0;
        var indices = new int[triangles.Length * 3];
        for (int i = 0; i < triangles.Length; i++)
        {
            var (a, b, c) = triangles[i];
            indices[i * 3] = a;
            indices[i * 3 + 1] = mirrored ? b : c;
            indices[i * 3 + 2] = mirrored ? c : b;
        }
        var box = new Stride.Core.Mathematics.BoundingBox(new(low.X, low.Y, low.Z), new(high.X, high.Y, high.Z));
        var points = new VertexBufferBinding(Buffer.Vertex.New(device, vertices), VertexPositionNormalTexture.Layout, vertices.Length);
        return MeshSimplifier.Levels(vertices, indices, settings.LodLevels, settings.LodQuality).Prepend(indices).Select(level => new Mesh
        {
            Draw = new MeshDraw
            {
                PrimitiveType = Stride.Graphics.PrimitiveType.TriangleList,
                VertexBuffers = [points],
                IndexBuffer = new IndexBufferBinding(Buffer.Index.New(device, level), true, level.Length),
                DrawCount = level.Length,
            },
            BoundingBox = box,
            BoundingSphere = Stride.Core.Mathematics.BoundingSphere.FromBox(box),
        }).ToArray();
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
