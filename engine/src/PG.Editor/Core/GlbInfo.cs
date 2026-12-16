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
}
