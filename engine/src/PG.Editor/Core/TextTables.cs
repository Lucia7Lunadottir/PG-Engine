using System.Text;
using System.Text.Json.Nodes;

namespace PG.Editor.Core;

/// <summary>
/// Переводы игры в редакторе (перенос с editor core/texts.py): таблицы CSV, первый столбец — key, остальные — языки.
/// В документе (раздел texts) таблица — {"languages": […], "rows": [[ключ, перевод, …], …], "mark": ","}. Читает её тот
/// же разбор, что и игра (PG.Core LocalizationTable). Каждая правка возвращает новую таблицу — записи документа не меняют.
/// </summary>
public static class TextTables
{
    public const string Key = "key";
    public static readonly string[] Suffixes = [".csv", ".tsv"];

    private static List<string> Strings(JsonNode? node) => node is JsonArray a ? [.. a.Select(v => (string)v!)] : [];

    private static List<List<string>> Rows(JsonObject table) => [.. table["rows"]!.AsArray().Select(r => Strings(r))];

    private static JsonObject Table(IEnumerable<string> languages, IEnumerable<IEnumerable<string>> rows, string mark) => new()
    {
        ["languages"] = new JsonArray([.. languages.Select(l => (JsonNode)l)]),
        ["rows"] = new JsonArray([.. rows.Select(r => (JsonNode)new JsonArray([.. r.Select(v => (JsonNode)v)]))]),
        ["mark"] = mark,
    };

    /// <summary>null — это не таблица переводов.</summary>
    public static JsonObject? Parse(string text) =>
        PG.LocalizationTable.Parse(text) is { } t ? Table(t.Languages, t.Rows.Select(r => new[] { r.Key }.Concat(r.Values)), t.Mark.ToString()) : null;

    private static string Quoted(string value, string mark)
    {
        bool special = value.Contains(mark) || value.Contains('"') || value.Contains('\n') || value.Contains('\r') || value != value.Trim();
        return special ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }

    public static string Write(JsonObject table, string newline = "\n")
    {
        var mark = (string)table["mark"]!;
        var text = new StringBuilder();
        foreach (var row in new[] { new[] { Key }.Concat(Strings(table["languages"])).ToList() }.Concat(Rows(table)))
            text.Append(string.Join(mark, row.Select(v => Quoted(v, mark)))).Append(newline);
        return text.ToString();
    }

    public static JsonObject Empty(params string[] languages) => Table(languages.Length > 0 ? languages : ["Russian", "English"], [], ",");

    /// <summary>Таблицы переводов проекта: {файл: таблица}; скрытые папки не смотрим.</summary>
    public static SortedDictionary<string, JsonObject> Files(string? project)
    {
        var result = new SortedDictionary<string, JsonObject>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(project)) return result;
        foreach (var path in Directory.EnumerateFiles(project, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(project, path).Replace('\\', '/');
            if (relative.Split('/').Any(p => p.StartsWith('.')) || !Suffixes.Contains(Path.GetExtension(path).ToLowerInvariant())) continue;
            try
            {
                if (Parse(new UTF8Encoding(false, true).GetString(File.ReadAllBytes(path))) is { } table) result[relative] = table;
            }
            catch (Exception e) when (e is IOException or DecoderFallbackException) { }
        }
        return result;
    }

    // --- вопросы ------------------------------------------------------------------------------------
    public static List<string> Languages(IEnumerable<JsonObject> tables) => [.. tables.SelectMany(t => Strings(t["languages"])).Where(n => n.Length > 0).Distinct()];

    /// <summary>{ключ: перевод}; не перевели — первый язык, где что-то есть, как в игре.</summary>
    public static Dictionary<string, string> Words(IEnumerable<JsonObject> tables, string language)
    {
        var result = new Dictionary<string, string>();
        foreach (var table in tables)
        {
            int own = Strings(table["languages"]).IndexOf(language) + 1;
            foreach (var row in Rows(table))
            {
                var text = own > 0 && own < row.Count && row[own].Length > 0 ? row[own] : row.Skip(1).FirstOrDefault(v => v.Length > 0) ?? "";
                if (text.Length > 0) result.TryAdd(row[0], text);
            }
        }
        return result;
    }

    /// <summary>Ключи, которые встречаются больше одного раза: игра возьмёт первый.</summary>
    public static HashSet<string> Repeated(IEnumerable<JsonObject> tables)
    {
        var (seen, twice) = (new HashSet<string>(), new HashSet<string>());
        foreach (var row in tables.SelectMany(Rows))
            if (!seen.Add(row[0])) twice.Add(row[0]);
        return twice;
    }

    /// <summary>(файл, номер строки) или null.</summary>
    public static (string File, int Row)? Find(IReadOnlyDictionary<string, JsonObject> tables, string key)
    {
        foreach (var (file, table) in tables)
        {
            var rows = Rows(table);
            for (int n = 0; n < rows.Count; n++)
                if (rows[n][0] == key) return (file, n);
        }
        return null;
    }

    // --- правки -------------------------------------------------------------------------------------
    private static JsonObject With(JsonObject table, List<string>? languages, List<List<string>> rows) =>
        Table(languages ?? Strings(table["languages"]), rows, (string)table["mark"]!);

    public static JsonObject WithCell(JsonObject table, int row, int column, string value)
    {
        var rows = Rows(table);
        rows[row][column] = value;
        return With(table, null, rows);
    }

    /// <summary>Новая строка; имя, если занято, получает номер. Возвращает (таблица, имя).</summary>
    public static (JsonObject Table, string Key) WithKey(JsonObject table, string key, IEnumerable<string>? taken = null)
    {
        var rows = Rows(table);
        var used = rows.Select(r => r[0]).Concat(taken ?? []).ToHashSet();
        var free = key;
        for (int n = 2; used.Contains(free); n++) free = $"{key}_{n}";
        rows.Add([free, .. Enumerable.Repeat("", Strings(table["languages"]).Count)]);
        return (With(table, null, rows), free);
    }

    public static JsonObject Without(JsonObject table, IEnumerable<int> rows)
    {
        var gone = rows.ToHashSet();
        return With(table, null, [.. Rows(table).Where((_, n) => !gone.Contains(n))]);
    }

    public static JsonObject WithLanguage(JsonObject table, string name)
    {
        var languages = Strings(table["languages"]);
        if (name.Length == 0 || languages.Contains(name)) return table;
        return With(table, [.. languages, name], [.. Rows(table).Select(r => (List<string>)[.. r, ""])]);
    }

    public static JsonObject WithoutLanguage(JsonObject table, string name)
    {
        var languages = Strings(table["languages"]);
        int n = languages.IndexOf(name) + 1;
        return With(table, [.. languages.Where(x => x != name)], [.. Rows(table).Select(r => (List<string>)[.. r.Take(n), .. r.Skip(n + 1)])]);
    }
}
