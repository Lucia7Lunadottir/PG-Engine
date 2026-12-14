using System.Text.Json;

namespace PG.Editor.Texts;

/// <summary>Что показывает окно «Языки» — ответ редактора на команду texts_state.</summary>
/// <param name="Tables">Таблицы переводов проекта: (файл, название).</param>
/// <param name="File">Открытая таблица.</param>
/// <param name="Languages">Языки открытой таблицы — её столбцы после ключа.</param>
/// <param name="Rows">Строки: ключ, потом перевод на каждый язык.</param>
/// <param name="Twice">Ключи, которые встречаются больше одного раза (во всех таблицах).</param>
/// <param name="Row">Выбранная строка; −1 — никакая.</param>
/// <param name="Revealed">Растёт, когда ключ просят показать: окно снимает поиск и прокручивает к нему.</param>
/// <param name="Preview">Языки для «языка игрока»; первый — пустой: язык самого игрока.</param>
/// <param name="Language">На каком языке редактор показывает игру сейчас.</param>
public sealed record TextsState(IReadOnlyList<(string File, string Title)> Tables, string File, IReadOnlyList<string> Languages, List<string[]> Rows,
    HashSet<string> Twice, int Row, int Revealed, IReadOnlyList<string> Preview, string Language)
{
    public static readonly TextsState Empty = new([], "", [], [], [], -1, 0, [""], "");

    public static TextsState Read(JsonElement s) => new(
        [.. s.GetProperty("tables").EnumerateArray().Select(t => (Text(t[0]), Text(t[1])))], Text(s.GetProperty("file")),
        [.. s.GetProperty("languages").EnumerateArray().Select(Text)],
        [.. s.GetProperty("rows").EnumerateArray().Select(r => r.EnumerateArray().Select(Text).ToArray())],
        [.. s.GetProperty("twice").EnumerateArray().Select(Text)], s.GetProperty("row").GetInt32(), s.GetProperty("revealed").GetInt32(),
        [.. s.GetProperty("preview").EnumerateArray().Select(Text)], Text(s.GetProperty("language")));

    private static string Text(JsonElement v) => v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    /// <summary>Сколько переводов не вписано (пустых ячеек, кроме ключа).</summary>
    public int Missing => Rows.Sum(row => row.Skip(1).Count(value => value.Length == 0));
}

/// <summary>Какие строки таблицы показывать.</summary>
public enum TextsFilter
{
    /// <summary>Все.</summary>
    All,
    /// <summary>Где хоть один перевод не вписан.</summary>
    Missing,
    /// <summary>Чей ключ встречается больше одного раза.</summary>
    Repeated,
}

/// <summary>Отбор строк таблицы: фильтр и поиск по ключу и переводам.</summary>
public static class TextsRows
{
    /// <summary>Номера строк, которые подходят под фильтр и в которых есть искомое (без учёта регистра).</summary>
    public static List<int> Shown(TextsState state, TextsFilter filter, string search)
    {
        string wanted = search.Trim();
        var shown = new List<int>();
        for (int n = 0; n < state.Rows.Count; n++)
        {
            var row = state.Rows[n];
            if (!Fits(state, row, filter)) continue;
            if (wanted.Length > 0 && !row.Any(value => value.Contains(wanted, StringComparison.OrdinalIgnoreCase))) continue;
            shown.Add(n);
        }
        return shown;
    }

    private static bool Fits(TextsState state, string[] row, TextsFilter filter) => filter switch
    {
        TextsFilter.Missing => row.Skip(1).Any(value => value.Length == 0),
        TextsFilter.Repeated => row.Length > 0 && state.Twice.Contains(row[0]),
        _ => true,
    };
}
