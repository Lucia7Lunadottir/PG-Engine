namespace PG.Import.Unity;

/// <summary>
/// Копирует нужные сцене файлы Unity в наш проект, каждый один раз, туда же, где он лежал у Unity. Ответ — путь внутри
/// проекта, как его пишут в сцене. Модели FBX, OBJ, BLEND переводит в .glb (convert — через Blender, его зовёт редактор)
/// и переносит пороги LOD. Python-предшественник: core/unity/unity_files.py (Bringer).
/// </summary>
public sealed class Bringer(UnityFiles files, string project, Func<string, string?>? convert = null)
{
    private static readonly string[] Models = [".fbx", ".obj", ".blend"];
    private readonly Dictionary<string, string> done = [];

    public UnityFiles Files => files;

    /// <summary>Файл по пути, а не по номеру: таблицы языков ищутся по содержимому.</summary>
    public string BringFile(string source)
    {
        var where = files.Relative(source);
        Copy(source, Path.Combine(project, where));
        return where;
    }

    /// <summary>Её таблицы языков: CSV, у которых первый столбец «key» (LOCALIZATION.md). Только из Assets: в пакетах — те же копии.</summary>
    public List<string> BringTables()
    {
        var found = new List<string>();
        foreach (var table in Directory.EnumerateFiles(files.Assets, "*.csv", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string head;
            try
            {
                using var reader = new StreamReader(table, detectEncodingFromByteOrderMarks: true);
                head = reader.ReadLine() ?? "";
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                continue;
            }
            if (head.Split(',')[0].Trim().Trim('"').Equals("key", StringComparison.OrdinalIgnoreCase)) found.Add(BringFile(table));
        }
        return found;
    }

    /// <summary>Файл по номеру; "" — нет такого. Модель — уже переведённая в .glb.</summary>
    public string Bring(string guid)
    {
        if (done.TryGetValue(guid, out var known)) return known;
        var result = "";
        if (files.Find(guid) is { } source && File.Exists(source))
        {
            var where = files.Relative(source);
            var target = Path.Combine(project, where);
            Copy(source, target);
            result = where;
            if (Models.Contains(Path.GetExtension(source).ToLowerInvariant()) && convert is not null)
            {
                var model = convert(target);
                result = model is null ? "" : Path.GetRelativePath(project, model).Replace('\\', '/');
                if (model is not null) UnityLods.Apply(model, UnityLods.FromFbxMeta(source));     // пороги LOD, как в её Unity
            }
        }
        return done[guid] = result;
    }

    private static void Copy(string source, string target)
    {
        if (File.Exists(target) && new FileInfo(target).Length == new FileInfo(source).Length) return;
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(source, target, overwrite: true);
        File.SetLastWriteTimeUtc(target, File.GetLastWriteTimeUtc(source));
    }
}
