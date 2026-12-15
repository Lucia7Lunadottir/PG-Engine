using System.Numerics;
using System.Text.Json;
using PG.Core;
using PG.Rendering.Assets;
using PG.Rendering.Impostors;

namespace PG.EditorHost;

/// <summary>
/// Сообщение thumbnail {"file", "size"}: превью модели (.glb, .gltf) или префаба (.pgprefab) для «Проекта».
/// Ответ — thumbnail {"file", "size", "rgba": base64} или {"file", "rgba": ""}, если рисовать нечего.
/// У префаба — все его MeshRenderer на своих местах (Transform по цепочке родителей), с их материалами.
/// </summary>
public sealed class ThumbnailMaker(Func<AssetLibrary> assets, Messages messages)
{
    public void Make(JsonElement m)
    {
        var c = new ComponentReader(m);
        string file = c.Text("file", "");
        int size = Math.Clamp((int)c.Float("size", 128), 16, 512);
        byte[]? rgba = null;
        try
        {
            rgba = Thumbnails.Picture(Pieces(file), size);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or JsonException or InvalidOperationException)
        {
            Console.Error.WriteLine($"{file}: {e.Message}");
        }
        messages.Send(new { type = "thumbnail", file, size, rgba = rgba is null ? "" : Convert.ToBase64String(rgba) });
    }

    private List<Thumbnails.Piece> Pieces(string file)
    {
        var library = assets();
        if (!file.EndsWith(".pgprefab", StringComparison.OrdinalIgnoreCase))
            return library.Model(file) is { } model ? [new(model, library.LooksOf(file, model, ""), Matrix4x4.Identity)] : [];
        if (library.Prefab(file) is not { } prefab || !prefab.TryGetProperty("items", out var items)) return [];
        var records = items.EnumerateObject().ToDictionary(p => p.Name, p => p.Value);
        var pieces = new List<Thumbnails.Piece>();
        foreach (var (id, record) in records)
        {
            if (!record.TryGetProperty("components", out var parts) || !parts.TryGetProperty("MeshRenderer", out var mesh)) continue;
            var r = new ComponentReader(mesh);
            if (library.Model(r.Text("Model", "")) is not { } model) continue;
            pieces.Add(new(model, library.LooksOf(r.Text("Model", ""), model, r.Text("Material", ""), new ComponentReader(r.Json("Materials"))), World(records, id)));
        }
        return pieces;
    }

    /// <summary>Место части в префабе: Transform её и всех родителей.</summary>
    private static Matrix4x4 World(Dictionary<string, JsonElement> records, string id)
    {
        var world = Matrix4x4.Identity;
        for (int depth = 0; depth < 64 && records.TryGetValue(id, out var record); depth++)
        {
            var t = record.TryGetProperty("components", out var parts) && parts.TryGetProperty("Transform", out var transform)
                ? PG.Core.Transform.Read(new ComponentReader(transform)) : PG.Core.Transform.Identity;
            world *= Matrix4x4.CreateScale(t.Scale) * Matrix4x4.CreateFromQuaternion(t.Rotation) * Matrix4x4.CreateTranslation(t.Position);
            if (!record.TryGetProperty("parent", out var parent) || parent.GetString() is not { } up) break;
            id = up;
        }
        return world;
    }
}
