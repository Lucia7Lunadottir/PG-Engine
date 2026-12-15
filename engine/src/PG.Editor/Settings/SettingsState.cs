using System.Text.Json;
using PG.Editor.Inspector;

namespace PG.Editor.Settings;

/// <summary>Страница в списке «Настроек». Words — по каким словам её находит поиск: название, поля, подсказки вроде «SSR».</summary>
public sealed record PageName(string Name, string Title, string Words);

/// <summary>Заголовок в списке страниц («Проект», «Сцена», «Инструменты») и страницы под ним.</summary>
public sealed record PageGroup(string Title, IReadOnlyList<PageName> Pages);

/// <summary>
/// Открытая страница. Kind: «project» — настройки проекта (значения в Values); «scene» — компонент сцены на объекте Target
/// (пусто — такого в сцене ещё нет); «link» — ссылка на другое окно; «embed» — другое окно целиком прямо на странице.
/// </summary>
public sealed record ShownPage(string Name, string Kind, string Title, string Hint, IReadOnlyList<SchemaField> Fields, JsonElement Values, string Target)
{
    public const string Project = "project";
    public const string Scene = "scene";
    public const string Link = "link";
    public const string Embed = "embed";

    public static readonly ShownPage None = new("", Link, "", "", [], default, "");

    /// <summary>Значение настройки проекта; нет — значение по умолчанию из описания поля.</summary>
    public JsonElement Value(SchemaField field) =>
        Values.ValueKind == JsonValueKind.Object && Values.TryGetProperty(field.Name, out var value) ? value : field.Default;
}

/// <summary>Что показывает окно «Настройки» — ответ редактора на команду settings_state.</summary>
public sealed record SettingsState(IReadOnlyList<PageGroup> Groups, string Page, ShownPage Shown)
{
    public static readonly SettingsState Empty = new([], "", ShownPage.None);

    public static SettingsState Read(JsonElement s)
    {
        List<PageGroup> groups = [.. s.GetProperty("groups").EnumerateArray().Select(Group)];
        var shown = s.GetProperty("shown");
        List<SchemaField> fields = [.. shown.GetProperty("fields").EnumerateArray().Select(Schema.Parse)];
        var page = new ShownPage(Text(shown, "name"), Text(shown, "kind"), Text(shown, "title"), Text(shown, "hint"), fields,
            shown.GetProperty("values").Clone(), Text(shown, "target"));
        return new SettingsState(groups, Text(s, "page"), page);
    }

    private static string Text(JsonElement of, string name) => of.GetProperty(name).GetString() ?? "";

    private static PageGroup Group(JsonElement g) =>
        new(Text(g, "title"), [.. g.GetProperty("pages").EnumerateArray().Select(p => new PageName(Text(p, "name"), Text(p, "title"), Text(p, "words")))]);

    /// <summary>Страницы, которые находит поиск (без учёта регистра); пустой поиск — все.</summary>
    public IReadOnlyList<PageName> Found(string search)
    {
        string wanted = search.Trim().ToLowerInvariant();
        return [.. Groups.SelectMany(g => g.Pages).Where(p => wanted.Length == 0 || p.Words.Contains(wanted, StringComparison.OrdinalIgnoreCase))];
    }
}

/// <summary>Какие поля страницы показывать при поиске.</summary>
public static class SettingsSearch
{
    /// <summary>Поля, в названии которых есть искомое; пусто — показывать все (и заголовки разделов тоже).</summary>
    public static HashSet<string> Fields(IReadOnlyList<SchemaField> fields, string search)
    {
        string wanted = search.Trim();
        if (wanted.Length == 0) return [];
        return [.. fields.Where(f => $"{f.Name} {Schema.Label(f.Name)}".Contains(wanted, StringComparison.OrdinalIgnoreCase)).Select(f => f.Name)];
    }
}
