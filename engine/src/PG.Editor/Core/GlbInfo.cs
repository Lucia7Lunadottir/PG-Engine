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
}
