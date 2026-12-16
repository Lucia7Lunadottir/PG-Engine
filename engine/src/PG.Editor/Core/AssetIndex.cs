using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PG.Editor.Core;

/// <summary>
/// Ссылки между файлами проекта и указатель «постоянный номер → где файл сейчас» (перенос с editor core/assets/asset_meta.py
/// и asset_index.py). Файл переименовали в редакторе — ссылки в сценах, материалах, анимациях исправляются (<see cref="Relinked"/>).
/// Переложили файловым менеджером — номер из паспорта тот же, путь другой (<see cref="Moves"/>); без паспорта файл узнаётся
/// по имени и размеру, и паспорт заводится на новом месте со старым номером.
/// </summary>
public static partial class AssetIndex
{
    public const string File = "assets.json";               // в Library: что где лежало в прошлый раз

    /// <summary>Где бывают ссылки на другие файлы.</summary>
    public static readonly string[] Linking = [".pgscene", ".pgprefab", ".pgdata", ".pgmat", ".pgshader", ".pgvfx", ".pgcontroller", ".pgtimeline", ".meta"];

    [GeneratedRegex(@"^guid:\s*([0-9a-fA-F]+)\s*$", RegexOptions.Multiline)]
    private static partial Regex UnityGuid();

    /// <summary>Копия данных, где путь old заменён на fresh. Понимает и «файл#клип», и файлы внутри переименованной папки.</summary>
    public static JsonNode? Relinked(JsonNode? value, string old, string fresh)
    {
        switch (value)
        {
            case JsonObject map:
                var result = new JsonObject();
                foreach (var (k, v) in map) result[Swap(k, old, fresh)] = Relinked(v, old, fresh);
                return result;
            case JsonArray list:
                return new JsonArray([.. list.Select(v => Relinked(v, old, fresh))]);
            case JsonValue v when v.TryGetValue<string>(out var text):
                return Swap(text, old, fresh) is var s && s != text ? JsonValue.Create(s) : v.DeepClone();
            default:
                return value?.DeepClone();
        }
    }

    private static string Swap(string text, string old, string fresh) =>
        text == old || text.StartsWith(old + "#") || text.StartsWith(old + "/") ? fresh + text[old.Length..] : text;

    /// <summary>Исправить ссылки в файлах проекта (кроме скрытых папок и skip). Возвращает изменённые.</summary>
    public static List<string> RelinkFiles(string project, string old, string fresh, IReadOnlyCollection<string>? skip = null)
    {
        var changed = new List<string>();
        foreach (var path in Directory.EnumerateFiles(project, "*", SearchOption.AllDirectories))
        {
            if (!Linking.Contains(Path.GetExtension(path)) || skip?.Contains(path) == true || Hidden(project, path)) continue;
            JsonNode? before;
            try
            {
                before = JsonNode.Parse(System.IO.File.ReadAllText(path));
            }
            catch (Exception e) when (e is IOException or System.Text.Json.JsonException) { continue; }
            var after = Relinked(before, old, fresh);
            if (PyJson.Write(after) == PyJson.Write(before)) continue;
            ProjectJson.Write(path, after!);
            changed.Add(path);
        }
        return changed;
    }

    private static bool Hidden(string project, string path) => Path.GetRelativePath(project, path).Replace('\\', '/').Split('/').Any(p => p.StartsWith('.'));

    /// <summary>Номер из паспорта: наш JSON или паспорт Unity (YAML). null — паспорта нет.</summary>
    public static string? GuidOf(string asset)
    {
        var meta = AssetMeta.PathOf(asset);
        if (!System.IO.File.Exists(meta)) return null;
        if (AssetMeta.Read(asset)["guid"] is JsonValue g && g.TryGetValue<string>(out var guid)) return guid;
        try
        {
            return UnityGuid().Match(System.IO.File.ReadAllText(meta)) is { Success: true } m ? m.Groups[1].Value : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>Файлы проекта, на которые бывают ссылки (по виду из Search), без скрытых папок и паспортов.</summary>
    public static IEnumerable<(string Path, string Inside)> Files(string project) =>
        Directory.EnumerateFiles(project, "*", SearchOption.AllDirectories)
            .Where(p => Search.FileTypes.Values.Any(s => s.Contains(Path.GetExtension(p).TrimStart('.').ToLowerInvariant())) && !Hidden(project, p))
            .Select(p => (p, Path.GetRelativePath(project, p).Replace('\\', '/')));

    /// <summary>Что переложили с прошлого раза: [(прежний путь, новый)] от папки проекта. Указатель обновляется.</summary>
    public static List<(string Old, string New)> Moves(string project)
    {
        var file = Path.Combine(ProjectLayout.LibraryOf(project), File);
        var known = ProjectJson.Read(file);
        var now = new JsonObject();
        var loose = new Dictionary<(string, long), string>();
        foreach (var (path, inside) in Files(project))
        {
            long size = new FileInfo(path).Length;
            if (GuidOf(path) is { } guid) now[guid] = new JsonObject { ["path"] = inside, ["size"] = size };
            else loose[(Path.GetFileName(path), size)] = path;           // без паспорта: узнаем по имени и размеру
        }
        var found = new List<(string, string)>();
        foreach (var (guid, node) in known)
        {
            var old = Records.Text(node?["path"]) ?? "";
            bool gone = !System.IO.File.Exists(Path.Combine(project, old));
            if (now[guid] is JsonObject here)
            {
                var path = (string)here["path"]!;
                if (path != old && gone) found.Add((old, path));
            }
            else if (gone && node?["size"] is JsonValue s && s.TryGetValue<long>(out var size) && loose.Remove((Path.GetFileName(old), size), out var twin))
            {
                AssetMeta.Write(twin, new Dictionary<string, JsonNode?> { ["guid"] = guid });       // паспорт на новом месте, номер прежний
                var path = Path.GetRelativePath(project, twin).Replace('\\', '/');
                now[guid] = new JsonObject { ["path"] = path, ["size"] = size };
                found.Add((old, path));
            }
        }
        foreach (var path in loose.Values)                                // новые файлы получают паспорт и номер
            now[(string)AssetMeta.Write(path, new Dictionary<string, JsonNode?>())["guid"]!] =
                new JsonObject { ["path"] = Path.GetRelativePath(project, path).Replace('\\', '/'), ["size"] = new FileInfo(path).Length };
        ProjectJson.Write(file, now);
        return found;
    }
}
