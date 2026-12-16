using System.IO.Compression;
using System.Text;
using PG.Import.Fbx;
using Xunit;

namespace PG.Import.Tests;

/// <summary>
/// Своё чтение двоичного FBX (её 16.12: «возьми данные из Blender» — знания о формате, не код). Сверено 16.12 с разбором
/// Blender (parse_fbx.py) на 80 её FBX из WWT-Mechanics и narfi-s-adventures: деревья узлов совпали целиком.
/// Здесь — маленький файл, собранный по описанию формата.
/// </summary>
public class FbxReaderTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("pg-fbx-").FullName;

    public void Dispose() => Directory.Delete(root, true);

    /// <summary>Двоичный FBX 7400: заголовок, узел Objects с узлом Geometry (имя, номер, сжатый массив вершин).</summary>
    private string Write()
    {
        using var body = new MemoryStream();
        var w = new BinaryWriter(body);
        w.Write("Kaydara FBX Binary  \0"u8);
        w.Write((byte)0x1a); w.Write((byte)0);
        w.Write(7400);
        void Node(string name, Action<BinaryWriter> values, int count, Action? children = null)
        {
            long start = body.Position;
            w.Write(0u); w.Write((uint)count); w.Write(0u);
            w.Write((byte)name.Length); w.Write(Encoding.ASCII.GetBytes(name));
            values(w);
            if (children is not null) { children(); w.Write(new byte[13]); }
            long end = body.Position;
            body.Position = start; w.Write((uint)end); body.Position = end;
        }
        Node("Objects", _ => { }, 0, () => Node("Geometry", v =>
        {
            v.Write((byte)'L'); v.Write(42L);
            var title = Encoding.UTF8.GetBytes("Box\0\u0001Geometry");
            v.Write((byte)'S'); v.Write(title.Length); v.Write(title);
            using var raw = new MemoryStream();
            using (var zip = new ZLibStream(raw, CompressionLevel.Fastest, true))
                foreach (var d in new[] { 1.0, 2.0, 3.0 }) zip.Write(BitConverter.GetBytes(d));
            v.Write((byte)'d'); v.Write(3); v.Write(1); v.Write((int)raw.Length); v.Write(raw.ToArray());
        }, 3));
        w.Write(new byte[13]);
        var path = Path.Combine(root, "box.fbx");
        File.WriteAllBytes(path, body.ToArray());
        return path;
    }

    [Fact]
    public void Nodes_names_values_and_packed_arrays()
    {
        var (file, version) = FbxReader.Read(Write());
        Assert.Equal(7400, version);
        var geometry = file.Child("Objects")!.Child("Geometry")!;
        Assert.Equal(42, geometry.Long(0));
        Assert.Equal("Geometry::Box", geometry.Text(1));
        Assert.Equal([1.0, 2.0, 3.0], geometry.Doubles(2));
    }

    [Fact]
    public void Not_an_fbx_is_refused()
    {
        var path = Path.Combine(root, "x.fbx");
        File.WriteAllText(path, "; FBX 7.4.0 project file (text)");
        Assert.Throws<InvalidDataException>(() => FbxReader.Read(path));
    }

    [Fact]
    public void Axes_and_units_go_to_gltf()
    {
        // Z вверх, Y вперёд со знаком минус, сантиметры (как у 3ds Max): ось Z файла → +Y glTF, единица — 0,01 м
        var props = new FbxNode("GlobalSettings", [], [new FbxNode("Properties70", [], [
            new FbxNode("P", ["UpAxis", "int", "Integer", "", 2], []), new FbxNode("P", ["FrontAxis", "int", "Integer", "", 1], []),
            new FbxNode("P", ["FrontAxisSign", "int", "Integer", "", -1], []), new FbxNode("P", ["CoordAxis", "int", "Integer", "", 0], [])])]);
        var axes = FbxToGlb.Axes(FbxProperties.Of(props));
        var up = System.Numerics.Vector3.Transform(new System.Numerics.Vector3(0, 0, 100), axes);
        Assert.Equal(1, up.Y, 5);
        var front = System.Numerics.Vector3.Transform(new System.Numerics.Vector3(0, 100, 0), axes);
        Assert.Equal(-1, front.Z, 5);
    }

    [Fact]
    public void Obj_with_two_objects_and_a_material()
    {
        File.WriteAllText(Path.Combine(root, "box.mtl"), "newmtl Red\nKd 1 0 0\n");
        File.WriteAllText(Path.Combine(root, "box.obj"), "mtllib box.mtl\no First\nv 0 0 0\nv 1 0 0\nv 1 1 0\nv 0 1 0\nusemtl Red\nf 1 2 3 4\no Second\nf -4 -3 -2\n");
        PG.Import.ObjModels.ObjToGlb.Convert(Path.Combine(root, "box.obj"), Path.Combine(root, "box.glb"));
        var model = SharpGLTF.Schema2.ModelRoot.Load(Path.Combine(root, "box.glb"));
        Assert.Equal(["First", "Second"], model.LogicalNodes.Select(n => n.Name));
        Assert.Equal(6, model.LogicalMeshes[0].Primitives[0].GetIndices().Count);       // четырёхугольник — два треугольника
        Assert.Equal("Red", model.LogicalMeshes[0].Primitives[0].Material.Name);
    }
}
