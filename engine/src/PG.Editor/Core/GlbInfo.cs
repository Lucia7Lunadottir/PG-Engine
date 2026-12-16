using System.Text.Json.Nodes;

namespace PG.Editor.Core;

/// <summary>
/// Оглавление файла .glb без самой модели (она бывает огромной) — перенос с editor core/assets/glb.py: имена клипов и
/// фигур мимики так, как их называют компоненты. Испорчен — FormatException.
/// </summary>
public static class GlbInfo
{
    private const uint JsonChunk = 0x4E4F534A;

    public static JsonObject Tree(string path)
    {
        using var file = File.OpenRead(path);
        var head = new byte[20];
        if (file.Read(head, 0, 20) < 20) throw new FormatException("bad .glb");
        uint size = BitConverter.ToUInt32(head, 12), kind = BitConverter.ToUInt32(head, 16);
        if (head[0] != 'g' || head[1] != 'l' || head[2] != 'T' || head[3] != 'F' || kind != JsonChunk) throw new FormatException("not a .glb file");
        var json = new byte[size];
        file.ReadExactly(json);
        try
        {
            return JsonNode.Parse(json) as JsonObject ?? throw new FormatException("bad .glb");
        }
        catch (System.Text.Json.JsonException e)
        {
            throw new FormatException("bad .glb", e);
        }
    }

    /// <summary>Названия клипов; без имени — «Clip n».</summary>
    public static List<string> Animations(string path) =>
        [.. (Tree(path)["animations"] as JsonArray ?? []).Select((a, n) => Records.Text(a?["name"]) is { Length: > 0 } name ? name : $"Clip {n + 1}")];

    /// <summary>Названия фигур мимики (BlendShapes) в том же порядке, что и в движке.</summary>
    public static List<string> Shapes(string path)
    {
        var names = new List<string>();
        foreach (var mesh in Tree(path)["meshes"] as JsonArray ?? [])
        {
            int count = (mesh!["primitives"] as JsonArray ?? throw new FormatException("mesh without primitives")).Max(p => (p!["targets"] as JsonArray)?.Count ?? 0);
            var own = (mesh["extras"]?["targetNames"] as JsonArray)?.Select(n => (string?)n ?? "").ToList() ?? [];
            for (int n = 0; n < count; n++) names.Add(n < own.Count ? own[n] : $"Shape {n + 1}");
        }
        return [.. names.Distinct()];
    }

    /// <summary>[(кость, родитель или null)], родитель всегда раньше ребёнка.</summary>
    public static List<(string Bone, string? Parent)> Bones(string path)
    {
        var tree = Tree(path);
        var nodes = tree["nodes"] as JsonArray ?? [];
        var joints = (tree["skins"] as JsonArray ?? []).SelectMany(s => s!["joints"]!.AsArray().Select(j => (int)j!)).ToHashSet();
        var above = new Dictionary<int, int>();
        for (int n = 0; n < nodes.Count; n++)
            foreach (var child in nodes[n]?["children"] as JsonArray ?? []) above[(int)child!] = n;
        var names = joints.ToDictionary(j => j, j => Records.Text(nodes[j]!["name"]) is { Length: > 0 } name ? name : $"Bone {j}");
        var result = new List<(string, string?)>();
        var line = joints.Order().Where(j => !above.TryGetValue(j, out var a) || !joints.Contains(a)).ToList();
        while (line.Count > 0)
        {
            int j = line[0];
            line.RemoveAt(0);
            result.Add((names[j], above.TryGetValue(j, out var parent) ? names.GetValueOrDefault(parent) : null));
            line = [.. (nodes[j]!["children"] as JsonArray ?? []).Select(c => (int)c!).Where(joints.Contains), .. line];
        }
        return result;
    }

    /// <summary>Узлы с деталями без материала (ствол дерева из FBX): им материал дают слотом по имени узла.</summary>
    private static List<string> Bare(JsonObject tree)
    {
        var meshes = tree["meshes"] as JsonArray ?? [];
        var nodes = tree["nodes"] as JsonArray ?? [];
        return [.. nodes.Select((node, n) => (node, n)).Where(p => p.node?["mesh"] is { } m && meshes[(int)m]!["primitives"]!.AsArray().Any(x => !x!.AsObject().ContainsKey("material")))
            .Select(p => Records.Text(p.node!["name"]) is { Length: > 0 } name ? name : $"Node {p.n}")];
    }

    /// <summary>Что внутри модели: для паспорта и «Свойств» (меши и их треугольники, материалы, кости, детали без материала, клипы, мимика).</summary>
    public static JsonObject Contents(string path)
    {
        var tree = Tree(path);
        var accessors = tree["accessors"] as JsonArray;
        long Size(JsonNode? p) => (long)accessors![(int)(p!["indices"] ?? p["attributes"]!["POSITION"])!]!["count"]! / 3;
        var meshes = new JsonObject();
        foreach (var (m, n) in (tree["meshes"] as JsonArray ?? []).Select((m, n) => (m, n)))
            meshes[Records.Text(m!["name"]) is { Length: > 0 } name ? name : $"Mesh {n + 1}"] = m["primitives"]!.AsArray().Sum(Size);
        return new JsonObject
        {
            ["meshes"] = meshes,
            ["materials"] = new JsonArray([.. (tree["materials"] as JsonArray ?? []).Select((m, n) => (JsonNode)(Records.Text(m?["name"]) is { Length: > 0 } name ? name : $"Material {n + 1}"))]),
            ["bones"] = (tree["skins"] as JsonArray ?? []).Select(s => s!["joints"]!.AsArray().Count).DefaultIfEmpty(0).Max(),
            ["bare"] = new JsonArray([.. Bare(tree).Select(b => (JsonNode)b)]),
            ["clips"] = new JsonArray([.. Animations(path).Select(c => (JsonNode)c)]),
            ["shapes"] = new JsonArray([.. Shapes(path).Select(c => (JsonNode)c)]),
        };
    }

    /// <summary>Материал модели: имя, значения для .pgmat (без картинки), номер картинки цвета или null.</summary>
    public sealed record GlbMaterial(string Name, JsonObject Values, int? Image);

    private static readonly Dictionary<string, string> ImageSuffix = new() { ["image/png"] = ".png", ["image/jpeg"] = ".jpg" };

    /// <summary>Цвет glTF линейный, а «#rrggbb» — нет.</summary>
    private static string Hex(JsonArray rgb) =>
        "#" + string.Concat(rgb.Take(3).Select(v =>
        {
            double c = Math.Min(1, Math.Max(0, Section.Number(v) ?? 0));
            double s = c <= .0031308 ? c * 12.92 : 1.055 * Math.Pow(c, 1 / 2.4) - .055;
            return ((int)Math.Round(255 * s, MidpointRounding.ToEven)).ToString("x2", System.Globalization.CultureInfo.InvariantCulture);
        }));

    /// <summary>Модель целиком: материалы и встроенные картинки (номер → расширение и байты). Испорчена — FormatException.</summary>
    public static (List<GlbMaterial> Materials, Dictionary<int, (string Suffix, byte[] Data)> Images) Read(string path)
    {
        var data = File.ReadAllBytes(path);
        if (data.Length < 12 || BitConverter.ToUInt32(data, 0) != 0x46546C67 || BitConverter.ToUInt32(data, 8) > data.Length) throw new FormatException("not a .glb file");
        int size = (int)BitConverter.ToUInt32(data, 8), at = 12;
        byte[]? json = null, binary = null;
        while (at + 8 <= size)
        {
            int length = (int)BitConverter.ToUInt32(data, at);
            uint kind = BitConverter.ToUInt32(data, at + 4);
            var chunk = data.AsSpan(at + 8, Math.Min(length, data.Length - at - 8)).ToArray();
            if (kind == JsonChunk) json ??= chunk;
            else if (kind == 0x004E4942) binary ??= chunk;
            at += 8 + length;
        }
        try
        {
            var tree = JsonNode.Parse(json ?? throw new FormatException("bad .glb"))!.AsObject();
            var images = new Dictionary<int, (string, byte[])>();
            foreach (var (image, number) in (tree["images"] as JsonArray ?? []).Select((x, n) => (x, n)))
            {
                if (image?["bufferView"] is not { } viewAt || Records.Text(image["mimeType"]) is not { } mime || !ImageSuffix.TryGetValue(mime, out var suffix)) continue;
                var view = tree["bufferViews"]![(int)viewAt]!;
                int start = (int)(Section.Number(view["byteOffset"]) ?? 0), length = (int)Section.Number(view["byteLength"])!;
                images[number] = (suffix, (binary ?? [])[start..(start + length)]);
            }
            var materials = new List<GlbMaterial>();
            foreach (var (material, number) in (tree["materials"] as JsonArray ?? []).Select((x, n) => (x!.AsObject(), n)))
            {
                var look = material["pbrMetallicRoughness"] as JsonObject ?? [];
                var color = look["baseColorFactor"] as JsonArray ?? new JsonArray(1, 1, 1, 1);
                var glow = material["emissiveFactor"] as JsonArray ?? new JsonArray(0, 0, 0);
                var values = new JsonObject
                {
                    ["Color"] = Hex(color), ["Metallic"] = Section.Number(look["metallicFactor"]) ?? 1.0, ["Roughness"] = Section.Number(look["roughnessFactor"]) ?? 1.0,
                    ["Opacity"] = Records.Text(material["alphaMode"]) == "BLEND" ? Section.Number(color[3]) ?? 1.0 : 1.0,
                };
                if (glow.Any(g => (Section.Number(g) ?? 0) != 0))
                {
                    values["Emission"] = Hex(glow);
                    values["EmissionPower"] = 1.0;
                }
                int? picture = look["baseColorTexture"] is JsonObject texture ? (int?)Section.Number(tree["textures"]![(int)Section.Number(texture["index"])!]!["source"]) : null;
                materials.Add(new GlbMaterial(Records.Text(material["name"]) is { Length: > 0 } name ? name : $"Material {number + 1}", values, picture));
            }
            return (materials, images);
        }
        catch (Exception e) when (e is InvalidOperationException or NullReferenceException or IndexOutOfRangeException or ArgumentException or System.Text.Json.JsonException)
        {
            throw new FormatException($"bad .glb: {e.Message}", e);
        }
    }
}
