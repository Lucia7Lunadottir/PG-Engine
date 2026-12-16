using System.Numerics;
using System.Runtime.InteropServices;
using SharpGLTF.Schema2;

namespace PG.Import.Fbx;

/// <summary>
/// FBX → .glb своим кодом (без Blender): узлы с их положением, сетки по материалам, материалы с цветом и картинкой.
/// Оси и единицы FBX (GlobalSettings) переводятся в glTF (Y вверх, метры) на корневом узле — как делает Blender.
/// Кости и скин — тоже (FbxSkin, BindPose), анимации — покадрово (FbxAnimation).
/// </summary>
public static class FbxToGlb
{
    /// <summary>Умеет ли свой код эту модель: любой двоичный FBX (сетки, материалы, кости, скин, анимации). Текстовый — нет.</summary>
    public static bool CanConvert(string source)
    {
        try
        {
            FbxReader.Read(source);
            return true;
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
        var made = new Made(model, Path.GetDirectoryName(Path.GetFullPath(source))!);
        Children(scene, 0, top, made);
        BindPose(scene, made);
        foreach (var (node, skin) in made.Skinned)              // кости — узлы, которые уже есть: скины — после всего дерева
        {
            var glb = model.CreateSkin(node.Name);
            // кости уже в позе привязки (BindPose); сетка в покое должна остаться, где стоит в файле:
            // IBM = (где сетка в мире) · (где кость в мире)⁻¹. Transform кластера не берём: у её файлов он у каждой кости свой
            // (экспортёр пишет туда уже относительную матрицу), а TransformLink — тот же, что поставил кость (сверено 16.12)
            var mesh = node.VisualParent!.WorldMatrix;
            glb.BindJoints([.. skin.Bones.Select(bone =>
            {
                Matrix4x4.Invert(made.Nodes[bone].WorldMatrix, out var inverse);
                return (made.Nodes[bone], mesh * inverse);
            })]);
            node.Skin = glb;
        }
        foreach (var take in FbxAnimation.Takes(scene)) Animate(model, scene, made, take, FbxAnimation.FrameRate(scene.Settings));
        model.SaveGLB(target);
    }

    /// <summary>
    /// Одна анимация FBX → анимация glTF: каждый анимированный узел снимается покадрово (частота файла), его положение в кадре —
    /// по формуле FBX с кадровыми сдвигом, поворотом и масштабом; время — от начала дубля.
    /// </summary>
    private static void Animate(ModelRoot model, FbxScene scene, Made made, FbxAnimation.Take take, double fps)
    {
        int frames = Math.Max(2, (int)Math.Round((take.Stop - take.Start) * fps) + 1);
        var animation = model.CreateAnimation(take.Name);
        foreach (var (id, curves) in take.Nodes)
        {
            if (!made.Nodes.TryGetValue(id, out var node)) continue;
            var properties = FbxProperties.Of(scene.Objects[id]);
            var (moves, turns, sizes) = (new Dictionary<float, Vector3>(), new Dictionary<float, Quaternion>(), new Dictionary<float, Vector3>());
            var previous = Quaternion.Identity;
            for (int f = 0; f < frames; f++)
            {
                double time = take.Start + f / fps;
                var local = FbxTransforms.Local(properties, curves.GetValueOrDefault("Lcl Translation")?.At(time),
                                                curves.GetValueOrDefault("Lcl Rotation")?.At(time), curves.GetValueOrDefault("Lcl Scaling")?.At(time));
                if (!Matrix4x4.Decompose(local, out var size, out var turn, out var move)) continue;
                if (Quaternion.Dot(turn, previous) < 0) turn = -turn;          // без скачка через полный оборот между кадрами
                previous = turn;
                float at = (float)(f / fps);
                (moves[at], turns[at], sizes[at]) = (move, Quaternion.Normalize(turn), size);
            }
            if (moves.Count < 2) continue;
            animation.CreateTranslationChannel(node, moves);
            animation.CreateRotationChannel(node, turns);
            animation.CreateScaleChannel(node, sizes);
        }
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

    /// <summary>
    /// Кости — в позе привязки, как у Blender: где кость была при привязке — TransformLink её кластера, иначе запись BindPose
    /// файла; остальные узлы — как в файле. Возвращает, сколько узлов передвинуто. (У её файлов поза привязки обычно совпадает
    /// с позой узлов; у других экспортёров — нет.)
    /// </summary>
    private static int BindPose(FbxScene scene, Made made)
    {
        var bound = new Dictionary<long, Matrix4x4>();
        foreach (var pose in scene.Objects.Values.Where(o => o.Name == "Pose" && o.Text(2) == "BindPose"))
            foreach (var p in pose.All("PoseNode"))
                if (p.Child("Node") is { } id && p.Child("Matrix") is { } m) bound[id.Long()] = FbxSkin.Matrix(m);
        foreach (var (_, skin) in made.Skinned)
            for (int n = 0; n < skin.Bones.Count; n++) bound[skin.Bones[n]] = skin.Links[n];
        var world = new Dictionary<long, Matrix4x4>();
        Matrix4x4 WorldOf(long id)
        {
            if (id == 0 || !scene.Objects.ContainsKey(id)) return Matrix4x4.Identity;
            if (world.TryGetValue(id, out var known)) return known;
            return world[id] = bound.TryGetValue(id, out var b) ? b : FbxTransforms.Local(FbxProperties.Of(scene.Objects[id])) * WorldOf(scene.ParentModel(id));
        }
        int moved = 0;
        foreach (var (id, node) in made.Nodes)
        {
            if (!bound.ContainsKey(id) || made.Meshes.Contains(id)) continue;          // сетки стоят, где в файле; двигаем кости
            Matrix4x4.Invert(WorldOf(scene.ParentModel(id)), out var up);
            node.LocalMatrix = WorldOf(id) * up;
            moved++;
        }
        return moved;
    }

    /// <summary>Что уже сделано в .glb: узлы по номерам моделей FBX, материалы, сетки со скином.</summary>
    private sealed class Made(ModelRoot model, string folder)
    {
        public ModelRoot Model { get; } = model;
        public string Folder { get; } = folder;
        public Dictionary<long, Node> Nodes { get; } = [];
        public Dictionary<long, Material> Materials { get; } = [];
        public List<(Node Node, FbxSkin Skin)> Skinned { get; } = [];

        /// <summary>Модели, у которых есть сетка: их не двигаем в позу привязки.</summary>
        public HashSet<long> Meshes { get; } = [];
    }

    private static void Children(FbxScene scene, long parent, Node into, Made made)
    {
        foreach (var (item, _) in scene.Below(parent, "Model"))
        {
            var properties = FbxProperties.Of(item);
            var node = made.Nodes[item.Long(0)] = into.CreateNode(FbxScene.Title(item));
            node.LocalMatrix = FbxTransforms.Local(properties);
            var geometry = scene.Below(item.Long(0), "Geometry").Select(g => g.Node).FirstOrDefault(g => g.Text(2) == "Mesh");
            if (geometry is not null)
            {
                made.Meshes.Add(item.Long(0));
                var own = scene.Below(item.Long(0), "Material").Select(m => m.Node).ToList();
                var skin = FbxSkin.Of(scene, geometry);
                // у сетки со скином место задают кости (IBM из Transform кластера), свой сдвиг сетки уже в нём
                var placed = skin is null ? FbxTransforms.Geometric(properties) : Matrix4x4.Identity;
                var mesh = Mesh(made.Model, FbxScene.Title(item), FbxMesh.Parts(geometry, skin?.Influences), placed,
                                n => n < own.Count ? Use(scene, own[n], made.Model, made.Materials, made.Folder) : null);
                if (mesh is not null && skin is null) node.Mesh = mesh;
                else if (mesh is not null)
                {
                    // узел со скином в glTF не двигается сам (его двигают кости): сетка — на своём ребёнке без сдвига
                    var holder = node.CreateNode(node.Name);
                    holder.Mesh = mesh;
                    made.Skinned.Add((holder, skin!));
                }
            }
            Children(scene, item.Long(0), node, made);
        }
    }

    internal static SharpGLTF.Schema2.Mesh? Mesh(ModelRoot model, string name, List<MeshPart> parts, Matrix4x4 placed, Func<int, Material?> material)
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
            if (part.Skin.Count == part.Positions.Count && part.Skin.Count > 0)
            {
                var joints = model.CreateAccessor();
                var bytes = part.Skin.SelectMany(s => new[] { (ushort)s.Joints.X, (ushort)s.Joints.Y, (ushort)s.Joints.Z, (ushort)s.Joints.W }).ToArray();
                joints.SetVertexData(model.UseBufferView(MemoryMarshal.AsBytes(bytes.AsSpan()).ToArray(), 0, BufferMode.ARRAY_BUFFER), 0, part.Skin.Count,
                                     new SharpGLTF.Memory.AttributeFormat(DimensionType.VEC4, EncodingType.UNSIGNED_SHORT, false));
                primitive.SetVertexAccessor("JOINTS_0", joints);
                primitive.SetVertexAccessor("WEIGHTS_0", Accessor(model, [.. part.Skin.Select(s => s.Weights)], DimensionType.VEC4));
            }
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
