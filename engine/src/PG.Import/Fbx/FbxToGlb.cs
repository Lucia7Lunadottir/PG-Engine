using System.Numerics;
using System.Runtime.InteropServices;
using SharpGLTF.Schema2;

namespace PG.Import.Fbx;

/// <summary>
/// FBX → .glb своим кодом (без Blender): узлы с их положением, сетки по материалам, материалы с цветом и картинкой.
/// Оси и единицы FBX (GlobalSettings) переводятся в glTF (Y вверх, метры) на корневом узле — как делает Blender.
/// Кости, скин и анимации — следующие шаги (см. docs/plan/STATUS.md «FBX без Blender»).
/// </summary>
public static class FbxToGlb
{
    /// <summary>Умеет ли свой код эту модель: пока — без костей (Deformer Skin) и без анимаций (AnimationCurveNode).</summary>
    public static bool CanConvert(string source)
    {
        try
        {
            var (root, _) = FbxReader.Read(source);
            var objects = root.Child("Objects")?.Children ?? [];
            return !objects.Any(o => o.Name == "Deformer" && o.Text(2) == "Skin" || o.Name == "AnimationCurveNode");
        }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            return false;
        }
    }

    public static void Convert(string source, string target)
    {
        var (root, _) = FbxReader.Read(source);
        var scene = new FbxScene(root);
        var model = ModelRoot.CreateModel();
        var top = model.UseScene("Scene").CreateNode(Path.GetFileNameWithoutExtension(source));
        top.LocalMatrix = Axes(scene.Settings);
        var materials = new Dictionary<long, Material>();
        Children(scene, 0, top, model, materials, Path.GetDirectoryName(Path.GetFullPath(source))!);
        model.SaveGLB(target);
    }

    /// <summary>
    /// Оси FBX → glTF и единицы → метры. UpAxis/FrontAxis/CoordAxis — номера осей (0 X, 1 Y, 2 Z) и знаки: какая ось файла
    /// смотрит вверх, вперёд и вправо. UnitScaleFactor — сколько сантиметров в единице файла.
    /// </summary>
    public static Matrix4x4 Axes(FbxProperties settings)
    {
        int up = (int)settings.Number("UpAxis", 1), front = (int)settings.Number("FrontAxis", 2), coord = (int)settings.Number("CoordAxis", 0);
        float upSign = (float)settings.Number("UpAxisSign", 1), frontSign = (float)settings.Number("FrontAxisSign", 1), coordSign = (float)settings.Number("CoordAxisSign", 1);
        float unit = (float)settings.Number("UnitScaleFactor", 1) / 100;
        // строки матрицы: куда в glTF идёт ось X, Y, Z файла (вправо → +X, вверх → +Y, вперёд → +Z)
        var rows = new Vector3[3];
        rows[coord] = new Vector3(coordSign, 0, 0);
        rows[up] = new Vector3(0, upSign, 0);
        rows[front] = new Vector3(0, 0, frontSign);
        return new Matrix4x4(rows[0].X, rows[0].Y, rows[0].Z, 0, rows[1].X, rows[1].Y, rows[1].Z, 0, rows[2].X, rows[2].Y, rows[2].Z, 0, 0, 0, 0, 1) * Matrix4x4.CreateScale(unit);
    }

    private static void Children(FbxScene scene, long parent, Node into, ModelRoot model, Dictionary<long, Material> materials, string folder)
    {
        foreach (var (item, _) in scene.Below(parent, "Model"))
        {
            var properties = FbxProperties.Of(item);
            var node = into.CreateNode(FbxScene.Title(item));
            node.LocalMatrix = FbxTransforms.Local(properties);
            var geometry = scene.Below(item.Long(0), "Geometry").Select(g => g.Node).FirstOrDefault(g => g.Text(2) == "Mesh");
            if (geometry is not null)
            {
                var own = scene.Below(item.Long(0), "Material").Select(m => m.Node).ToList();
                var placed = FbxTransforms.Geometric(properties);
                var mesh = Mesh(model, FbxScene.Title(item), FbxMesh.Parts(geometry), placed, n => n < own.Count ? Use(scene, own[n], model, materials, folder) : null);
                if (mesh is not null) node.Mesh = mesh;
            }
            Children(scene, item.Long(0), node, model, materials, folder);
        }
    }

    private static SharpGLTF.Schema2.Mesh? Mesh(ModelRoot model, string name, List<MeshPart> parts, Matrix4x4 placed, Func<int, Material?> material)
    {
        if (parts.All(p => p.Indices.Count == 0)) return null;
        var mesh = model.CreateMesh(name);
        Matrix4x4.Invert(placed, out var inverse);
        var turn = Matrix4x4.Transpose(inverse);
        foreach (var part in parts.Where(p => p.Indices.Count > 0))
        {
            var primitive = mesh.CreatePrimitive();
            primitive.SetVertexAccessor("POSITION", Accessor(model, [.. part.Positions.Select(p => Vector3.Transform(p, placed))], DimensionType.VEC3));
            primitive.SetVertexAccessor("NORMAL", Accessor(model, [.. part.Normals.Select(n => SafeNormal(Vector3.TransformNormal(n, turn)))], DimensionType.VEC3));
            primitive.SetVertexAccessor("TEXCOORD_0", Accessor(model, [.. part.Uvs], DimensionType.VEC2));
            var indices = model.CreateAccessor();
            indices.SetIndexData(model.UseBufferView(MemoryMarshal.AsBytes(part.Indices.Select(i => (uint)i).ToArray().AsSpan()).ToArray(), 0, BufferMode.ELEMENT_ARRAY_BUFFER), 0, part.Indices.Count, IndexEncodingType.UNSIGNED_INT);
            primitive.SetIndexAccessor(indices);
            primitive.DrawPrimitiveType = PrimitiveType.TRIANGLES;
            if (material(part.Material) is { } m) primitive.Material = m;
        }
        return mesh;
    }

    private static Vector3 SafeNormal(Vector3 n) => n.LengthSquared() > 1e-12f ? Vector3.Normalize(n) : Vector3.UnitY;

    private static Accessor Accessor<T>(ModelRoot model, T[] values, DimensionType kind) where T : struct
    {
        var accessor = model.CreateAccessor();
        var view = model.UseBufferView(MemoryMarshal.AsBytes(values.AsSpan()).ToArray(), 0, BufferMode.ARRAY_BUFFER);
        accessor.SetVertexData(view, 0, values.Length, new SharpGLTF.Memory.AttributeFormat(kind, EncodingType.FLOAT, false));
        return accessor;
    }

    /// <summary>Материал FBX: имя, цвет (DiffuseColor) и картинка (текстура, прицепленная к DiffuseColor).</summary>
    private static Material Use(FbxScene scene, FbxNode fbx, ModelRoot model, Dictionary<long, Material> made, string folder)
    {
        if (made.TryGetValue(fbx.Long(0), out var known)) return known;
        var material = made[fbx.Long(0)] = model.CreateMaterial(FbxScene.Title(fbx));
        var properties = FbxProperties.Of(fbx);
        var color = properties.Vector(properties.Has("DiffuseColor") ? "DiffuseColor" : "Diffuse", Vector3.One);
        material.InitializePBRMetallicRoughness();
        material.FindChannel("BaseColor")!.Value.Parameters[0].Value = new Vector4(color, 1);
        var texture = scene.Below(fbx.Long(0), "Texture").FirstOrDefault(t => t.Property is "DiffuseColor" or "Diffuse" or "Maya|baseColor").Node;
        if (texture is not null && Picture(texture, folder) is { } picture)
        {
            var image = model.UseImage(new SharpGLTF.Memory.MemoryImage(picture));
            material.FindChannel("BaseColor")!.Value.SetTexture(0, image);
        }
        return material;
    }

    /// <summary>Файл картинки текстуры: как записан, рядом с FBX, или по имени в его папке и ниже.</summary>
    private static string? Picture(FbxNode texture, string folder)
    {
        var names = new[] { texture.Child("RelativeFilename")?.Text() ?? "", texture.Child("FileName")?.Text() ?? "" }.Where(n => n.Length > 0).Select(n => n.Replace('\\', '/')).ToList();
        foreach (var name in names)
        {
            var path = Path.IsPathRooted(name) ? name : Path.Combine(folder, name);
            if (File.Exists(path)) return path;
        }
        foreach (var name in names.Select(Path.GetFileName).Where(n => !string.IsNullOrEmpty(n)))
            if (Directory.EnumerateFiles(folder, name!, SearchOption.AllDirectories).FirstOrDefault() is { } found) return found;
        return null;
    }
}
