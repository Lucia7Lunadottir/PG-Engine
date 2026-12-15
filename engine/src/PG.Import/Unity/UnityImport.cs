using System.Text.Json.Nodes;

namespace PG.Import.Unity;

/// <summary>Итог переноса одного файла: куда положен (null — не вышло), что потерялось, почему не вышло.</summary>
public sealed record ImportResult(string? Target, IReadOnlyList<string> Lost, string Error = "");

/// <summary>
/// Префабы и сцены Unity в наш проект: бросили файл — появился .pgprefab или .pgscene. Уже переведённый не трогается:
/// в нём могут быть правки. Префаб с частицами — <see cref="ParticlePrefab"/>, остальное (деревья, дома, сцены) —
/// <see cref="SceneConverter"/>; модели — через Blender. Python-предшественник: editor/pg_editor/app/unity.py.
/// </summary>
public static class UnityImport
{
    public const string PrefabFolder = "Prefabs", PrefabSuffix = ".pgprefab", SceneFolder = "Scenes";

    /// <summary>Формат наших файлов (document.FORMAT, prefab_files.FORMAT).</summary>
    public const int Format = 1;

    public static bool IsUnity(string path) => Path.GetExtension(path).ToLowerInvariant() is ".prefab" or ".unity";

    /// <summary>
    /// Перевести source в папку folder (пусто — Prefabs или Scenes проекта). generated — папка описания схемы, которое
    /// пишет движок (components.json, settings.json).
    /// </summary>
    public static ImportResult Bring(string project, string source, string? folder, string generated)
    {
        bool scene = Path.GetExtension(source).Equals(".unity", StringComparison.OrdinalIgnoreCase);
        var home = string.IsNullOrEmpty(folder) ? Path.Combine(project, scene ? SceneFolder : PrefabFolder) : folder;
        var target = Path.Combine(home, Path.GetFileNameWithoutExtension(source).Trim() + (scene ? ".pgscene" : PrefabSuffix));
        if (!scene && File.Exists(target)) return new(target, []);
        bool particles = !scene && ParticlePrefab.HasParticles(source);
        var assets = UnityFiles.AssetsAround(source);
        if (assets is null && !particles) return new(null, [], "not inside a Unity Assets folder");
        // префаб частиц можно и без проекта Unity рядом: тогда его материалы и картинки не найдутся (как раньше в Python)
        assets ??= Path.Combine(Path.GetDirectoryName(Path.GetFullPath(source))!, ".no-unity-project");
        var settings = Path.Combine(generated, "settings.json");
        var setup = new ImportSetup(UnityFiles.Of(assets), project, ComponentSchema.Read(Path.Combine(generated, "components.json")),
            FieldDefaults.Page(settings, "material"), FieldDefaults.Page(settings, "model"), path => Blender.ConvertNow(path));
        try
        {
            JsonObject file;
            List<string> lost;
            if (particles)
            {
                var prefab = new ParticlePrefab(source, setup);
                var content = prefab.Run();
                (file, lost) = (new JsonObject { ["format"] = Format, ["root"] = content["root"]!.DeepClone(), ["items"] = content["items"]!.DeepClone() }, [.. prefab.Lost.Order()]);
            }
            else
            {
                var (items, missing) = new SceneConverter(source, setup).Run();
                lost = scene ? [.. missing.OrderByDescending(p => p.Value).Select(p => $"{p.Key} ×{p.Value}")] : [.. missing.Keys.Order(StringComparer.Ordinal)];
                if (scene) file = new JsonObject { ["format"] = Format, ["scene"] = items };
                else
                {
                    var roots = items.Where(p => p.Value!["parent"] is null).Select(p => p.Key).ToList();
                    if (roots.Count != 1) return new(null, [], $"{roots.Count} roots");
                    file = new JsonObject { ["format"] = Format, ["root"] = roots[0], ["items"] = items };
                }
            }
            ProjectJson.Write(target, file);
            return new(target, lost);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            return new(null, [], e.Message);
        }
    }
}
