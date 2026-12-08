using PG.Core;
using PG.Rendering;

namespace PG.EditorHost;

/// <summary>Языки идущей игры: читает таблицы проекта и прячет объекты, которых на этом языке нет.</summary>
public sealed class PlayLanguages(SceneView view)
{
    private const string PrefsFile = "Prefs.json";

    private readonly HashSet<string> hidden = [];
    private object? known;
    private int seen = -1;
    private string? folder;
    private string wanted = "";

    /// <summary>language — выбран в редакторе; пусто — как у игрока.</summary>
    public void Load(string? project, string language)
    {
        (folder, wanted) = (project, language);
        Prefs.Open(project is null ? null : Path.Combine(ProjectFolders.Library(project), PrefsFile));
        Localization.Load(Tables(project), file => folder is not null && File.Exists(Path.Combine(folder, file)), language);
    }

    /// <summary>Таблицы поправили; язык, который выбрал игрок, остаётся.</summary>
    public void Reload()
    {
        if (folder is null) return;
        var now = Localization.Language;
        Localization.Load(Tables(folder), file => File.Exists(Path.Combine(folder, file)), now.Length > 0 ? now : wanted);
    }

    /// <summary>Таблица — любой файл CSV или TSV, у которого первый столбец называется key.</summary>
    public static List<LocalizationTable> Tables(string? project)
    {
        var result = new List<LocalizationTable>();
        if (project is null || !Directory.Exists(project)) return result;
        var look = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };
        foreach (var path in new[] { "*.csv", "*.tsv" }.SelectMany(mask => Directory.EnumerateFiles(project, mask, look)).Order(StringComparer.Ordinal))
            try
            {
                if (LocalizationTable.Parse(File.ReadAllText(path)) is { } table) result.Add(table);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"localization: {e.Message}");
            }
        return result;
    }

    public void Step()
    {
        var list = view.Records.With(nameof(LanguageOnly));
        if (ReferenceEquals(list, known) && seen == Localization.Version) return;
        (known, seen) = (list, Localization.Version);
        foreach (var (id, record) in list)
        {
            bool fits = LanguageOnly.Read(new ComponentReader(record.Components[nameof(LanguageOnly)])).Fits(Localization.Language);
            if (fits ? hidden.Remove(id) : hidden.Add(id)) new ObjectLink(id).SetActive(fits);
        }
    }
}
