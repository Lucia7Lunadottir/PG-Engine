using System.Collections.Concurrent;
using System.Globalization;

namespace PG;

/// <summary>Переводы: <c>text.Value = Localization.Get("menu.start");</c> Звать можно из любой системы.</summary>
public static class Localization
{
    private const string Saved = "Language";

    private static readonly Dictionary<string, string> Own = new()
    {
        ["Russian"] = "Русский", ["English"] = "English", ["Ukrainian"] = "Українська", ["Spanish"] = "Español", ["German"] = "Deutsch", ["French"] = "Français", ["Italian"] = "Italiano", ["Portuguese"] = "Português",
        ["Japanese"] = "日本語", ["ChineseSimplified"] = "简体中文", ["ChineseTraditional"] = "繁體中文", ["Korean"] = "한국어", ["Polish"] = "Polski", ["Turkish"] = "Türkçe", ["Czech"] = "Čeština", ["Arabic"] = "العربية",
    };

    private static readonly Dictionary<string, string> Codes = new()
    {
        ["ru"] = "Russian", ["en"] = "English", ["uk"] = "Ukrainian", ["es"] = "Spanish", ["de"] = "German", ["fr"] = "French", ["it"] = "Italian", ["pt"] = "Portuguese",
        ["ja"] = "Japanese", ["zh"] = "ChineseSimplified", ["ko"] = "Korean", ["pl"] = "Polish", ["tr"] = "Turkish", ["cs"] = "Czech", ["ar"] = "Arabic",
    };

    private static readonly ConcurrentDictionary<string, string> files = [];
    private static Func<string, bool> exists = static _ => false;
    private static IReadOnlyList<LocalizationTable> tables = [];
    private static IReadOnlyDictionary<string, string> words = new Dictionary<string, string>();

    /// <summary>Какие языки есть в таблицах.</summary>
    public static IReadOnlyList<string> Languages { get; private set; } = [];

    /// <summary>Какой сейчас, как в заголовке таблицы: Russian.</summary>
    public static string Language { get; private set; } = "";

    /// <summary>Игрок сменил язык.</summary>
    public static event Action<string>? Changed;

    /// <summary>Растёт при каждой смене языка: так дешевле проверить, чем подписываться.</summary>
    public static int Version { get; private set; }

    /// <summary>Перевод. Нет такого ключа — otherwise, а если и его нет, сам ключ.</summary>
    public static string Get(string key, string otherwise = "") => words.TryGetValue(key, out var text) ? text : otherwise.Length > 0 ? otherwise : key;

    /// <summary>С числами и именами: в таблице «Осталось {0} монет», в коде <c>Localization.Format("coins", 5)</c>.</summary>
    public static string Format(string key, params object[] values)
    {
        try
        {
            return string.Format(CultureInfo.InvariantCulture, Get(key), values);
        }
        catch (FormatException)
        {
            return Get(key);        // переводчик ошибся в скобках: игра важнее
        }
    }

    public static bool Has(string key) => words.ContainsKey(key);

    /// <summary>Язык на нём самом, для меню: «Русский».</summary>
    public static string NameOf(string language) => Own.GetValueOrDefault(language, language);

    /// <summary>Сменить язык. Запомнится до следующего запуска.</summary>
    public static void SetLanguage(string language)
    {
        if (!Languages.Contains(language) || language == Language) return;
        Prefs.SetString(Saved, language);
        Use(language);
    }

    /// <summary>Файл для этого языка: рядом с «Logo.png» лежит «Logo.Russian.png». Нет его — обычный.</summary>
    public static string FileFor(string path)
    {
        if (Language.Length == 0 || string.IsNullOrEmpty(path)) return path;
        return files.GetOrAdd(path, static p =>
        {
            var own = Path.ChangeExtension(p, $".{Language}{Path.GetExtension(p)}");
            return exists(own) ? own : p;
        });
    }

    // --- для движка ----------------------------------------------------------------------
    /// <summary>wanted — язык, выбранный в редакторе; пусто — как у игрока.</summary>
    internal static void Load(IReadOnlyList<LocalizationTable> all, Func<string, bool> fileExists, string wanted = "")
    {
        exists = fileExists;
        tables = all;
        Languages = [.. all.SelectMany(t => t.Languages).Where(l => l.Length > 0).Distinct()];
        Use(new[] { wanted, Prefs.GetString(Saved), Codes.GetValueOrDefault(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, ""), "English" }.FirstOrDefault(Languages.Contains) ?? Languages.FirstOrDefault() ?? "");
    }

    /// <summary>Готовые слова: дизайнер присылает их сам.</summary>
    internal static void Use(IReadOnlyDictionary<string, string> ready) => words = ready;

    private static void Use(string language)
    {
        var result = new Dictionary<string, string>();
        foreach (var table in tables)
        {
            int own = table.Languages.IndexOf(language);
            foreach (var (key, values) in table.Rows)
            {
                // не перевели — берём первый язык, где что-то есть: пустая кнопка хуже чужого языка
                var text = own >= 0 && values[own].Length > 0 ? values[own] : values.FirstOrDefault(v => v.Length > 0);
                if (text is not null) result.TryAdd(key, text);
            }
        }
        (words, Language) = (result, language);
        files.Clear();
        Version++;
        Changed?.Invoke(language);
    }
}
