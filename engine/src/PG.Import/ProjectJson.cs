using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PG.Import;

/// <summary>
/// Наши JSON-файлы проекта (.pgmat, .pgprefab, .pgscene, паспорта .meta) так же, как их пишет редактор
/// (document.write_file): отступ в один пробел, русские буквы как есть. Пишется рядом и подменяется — сбой не портит старый.
/// </summary>
public static class ProjectJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true, IndentSize = 1, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static void Write(string path, JsonNode value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temp = path + ".saving";
        File.WriteAllText(temp, value.ToJsonString(Options));
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>Файл как объект; нет или испорчен — пустой.</summary>
    public static JsonObject Read(string path)
    {
        try
        {
            return JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? [];
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}

/// <summary>
/// Паспорт файла проекта: Pony.glb → Pony.glb.meta. Внутри постоянный номер (guid) и настройки импорта (import).
/// Python-предшественник: core/assets/asset_meta.py.
/// </summary>
public static class AssetMeta
{
    public static string PathOf(string asset) => asset + ".meta";

    public static JsonObject Read(string asset) => ProjectJson.Read(PathOf(asset));

    /// <summary>Дописать части паспорта. Номер даётся один раз и навсегда.</summary>
    public static JsonObject Write(string asset, IReadOnlyDictionary<string, JsonNode?> parts)
    {
        var meta = Read(asset);
        foreach (var (key, value) in parts) meta[key] = value?.DeepClone();
        if (meta["guid"] is not JsonValue v || !v.TryGetValue(out string? _)) meta["guid"] = Guid.NewGuid().ToString("N");
        ProjectJson.Write(PathOf(asset), meta);
        return meta;
    }
}
