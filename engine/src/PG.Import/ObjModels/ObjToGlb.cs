using System.Globalization;
using System.Numerics;
using PG.Import.Fbx;
using SharpGLTF.Schema2;

namespace PG.Import.ObjModels;

/// <summary>
/// OBJ → .glb своим кодом (её решение 16.12: без Blender). Текстовый формат: v — точка, vt — UV, vn — нормаль, f — многоугольник
/// (номера с 1, отрицательные — от конца), o — новый объект (свой узел, как у Blender), usemtl — материал дальше по файлу,
/// mtllib — файл материалов .mtl (newmtl, Kd — цвет, map_Kd — картинка, d — непрозрачность). Оси как у glTF (Y вверх).
/// </summary>
public static class ObjToGlb
{
    private sealed class Part(string name)
    {
        public string Name { get; } = name;
        public Dictionary<string, MeshPart> ByMaterial { get; } = [];
        public List<string> Order { get; } = [];
    }

    private sealed record Look(string Name, Vector3 Color, float Alpha, string Picture);

    public static void Convert(string source, string target)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(source))!;
        var (points, uvs, normals) = (new List<Vector3>(), new List<Vector2>(), new List<Vector3>());
        var parts = new List<Part>();
        var looks = new Dictionary<string, Look>();
        var part = new Part(Path.GetFileNameWithoutExtension(source));
        var material = "";
        foreach (var raw in File.ReadLines(source))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            var bits = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            switch (bits[0])
            {
                case "v": points.Add(new Vector3(F(bits, 1), F(bits, 2), F(bits, 3))); break;
                case "vt": uvs.Add(new Vector2(F(bits, 1), 1 - F(bits, 2))); break;          // у glTF V сверху вниз
                case "vn": normals.Add(new Vector3(F(bits, 1), F(bits, 2), F(bits, 3))); break;
                case "o":
                    if (part.Order.Count > 0) parts.Add(part);
                    part = new Part(line[1..].Trim());
                    break;
                case "usemtl": material = line[6..].Trim(); break;
                case "mtllib": Materials(Path.Combine(folder, line[6..].Trim()), looks); break;
                case "f": Face(bits, part, material, points, uvs, normals); break;
            }
        }
        if (part.Order.Count > 0) parts.Add(part);
        var model = ModelRoot.CreateModel();
        var scene = model.UseScene("Scene");
        var made = new Dictionary<string, Material>();
        foreach (var p in parts)
        {
            var list = p.Order.Select(m => p.ByMaterial[m]).ToList();
            var mesh = FbxToGlb.Mesh(model, p.Name, list, Matrix4x4.Identity, n => Use(model, p.Order[list.FindIndex(x => x.Material == n)], looks, made, folder));
            if (mesh is not null) scene.CreateNode(p.Name).Mesh = mesh;
        }
        model.SaveGLB(target);
    }

    private static float F(string[] bits, int n) =>
        n < bits.Length && float.TryParse(bits[n], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;

    /// <summary>Номер из «f»: с 1, отрицательный — от конца списка; нет — -1.</summary>
    private static int Index(string text, int count) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? (n < 0 ? count + n : n - 1) : -1;

    private static void Face(string[] bits, Part part, string material, List<Vector3> points, List<Vector2> uvs, List<Vector3> normals)
    {
        if (!part.ByMaterial.TryGetValue(material, out var mesh))
        {
            mesh = part.ByMaterial[material] = new MeshPart(part.Order.Count);
            part.Order.Add(material);
        }
        var corners = bits.Skip(1).Select(b => b.Split('/')).Select(c =>
            (P: Index(c[0], points.Count), T: c.Length > 1 ? Index(c[1], uvs.Count) : -1, N: c.Length > 2 ? Index(c[2], normals.Count) : -1)).ToList();
        if (corners.Count < 3 || corners.Any(c => c.P < 0 || c.P >= points.Count)) return;
        var flat = Vector3.Cross(points[corners[1].P] - points[corners[0].P], points[corners[2].P] - points[corners[0].P]);
        flat = flat.LengthSquared() > 1e-20f ? Vector3.Normalize(flat) : Vector3.UnitY;      // нормалей нет — у многоугольника своя
        var made = corners.Select(c => mesh.Add(c.P, points[c.P], c.N >= 0 && c.N < normals.Count ? normals[c.N] : flat,
                                                c.T >= 0 && c.T < uvs.Count ? uvs[c.T] : Vector2.Zero)).ToList();
        for (int k = 1; k + 1 < made.Count; k++) mesh.Indices.AddRange([made[0], made[k], made[k + 1]]);
    }

    private static void Materials(string path, Dictionary<string, Look> looks)
    {
        if (!File.Exists(path)) return;
        string name = "";
        var (color, alpha, picture) = (Vector3.One, 1f, "");
        void Done()
        {
            if (name.Length > 0) looks[name] = new Look(name, color, alpha, picture);
        }
        foreach (var raw in File.ReadLines(path))
        {
            var line = raw.Trim();
            var bits = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (bits.Length == 0) continue;
            switch (bits[0])
            {
                case "newmtl":
                    Done();
                    (name, color, alpha, picture) = (line[6..].Trim(), Vector3.One, 1f, "");
                    break;
                case "Kd": color = new Vector3(F(bits, 1), F(bits, 2), F(bits, 3)); break;
                case "d": alpha = F(bits, 1); break;
                case "map_Kd": picture = bits[^1]; break;
            }
        }
        Done();
    }

    private static Material? Use(ModelRoot model, string name, Dictionary<string, Look> looks, Dictionary<string, Material> made, string folder)
    {
        if (name.Length == 0) return null;
        if (made.TryGetValue(name, out var known)) return known;
        var material = made[name] = model.CreateMaterial(name);
        material.InitializePBRMetallicRoughness();
        var look = looks.GetValueOrDefault(name) ?? new Look(name, Vector3.One, 1, "");
        material.FindChannel("BaseColor")!.Value.Parameters[0].Value = new Vector4(look.Color, look.Alpha);
        var picture = look.Picture.Length > 0 ? Path.Combine(folder, look.Picture.Replace('\\', '/')) : "";
        if (picture.Length > 0 && !File.Exists(picture)) picture = Path.Combine(folder, Path.GetFileName(look.Picture));
        if (File.Exists(picture)) material.FindChannel("BaseColor")!.Value.SetTexture(0, model.UseImage(new SharpGLTF.Memory.MemoryImage(picture)));
        return material;
    }
}
