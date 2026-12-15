using System.Numerics;
using System.Text.Json;
using PG.Editor.Hierarchy;
using PG.Editor.UiCanvas;
using PG.Pages;
using PG.UIElements;

namespace PG.Editor.PageDesigner;

/// <summary>
/// Элемент страницы, как его разложил движок. Written — он написан в HTML (а не создан движком сам: кусочек текста,
/// украшение); Absolute — стоит свободно (position: absolute); Row — его дети идут в ряд; Bare — пустышка, которую не видно.
/// </summary>
public sealed record PageElement(Rect Box, int Parent, bool Hidden, bool Written, bool Absolute, bool Row, bool Bare);

/// <summary>Что прислал редактор для дизайнера страниц (команда page_state). Элементы — по номерам; нулевой — сама страница.</summary>
public sealed class PageState
{
    public static readonly PageState Empty = new();

    public long Version { get; private init; } = -1;

    /// <summary>Файл открытой страницы; пусто — страница не открыта.</summary>
    public string File { get; private init; } = "";

    /// <summary>Экран в точках страницы.</summary>
    public Vector2 Screen { get; private init; } = new(1280, 800);

    public IReadOnlyList<UiDraw> Draws { get; private init; } = [];

    public IReadOnlyList<PageElement> Elements { get; private init; } = [];

    /// <summary>Строки списка элементов: только написанные в HTML. Id строки — номер элемента.</summary>
    public IReadOnlyList<HierarchyRow> Rows { get; private init; } = [];

    /// <summary>Номер выделенного элемента; -1 — ничего.</summary>
    public int Selected { get; private init; } = -1;

    /// <summary>У выделенного можно править надпись (двойной щелчок).</summary>
    public bool Writes { get; private init; }

    /// <summary>Надпись выделенного.</summary>
    public string Text { get; private init; } = "";

    /// <summary>Что можно добавить: (вид, название).</summary>
    public IReadOnlyList<(string Kind, string Title)> Snippets { get; private init; } = [];

    /// <summary>Выделенный элемент; null — ничего не выделено.</summary>
    public PageElement? Chosen => Selected > 0 && Selected < Elements.Count ? Elements[Selected] : null;

    public static PageState Read(JsonElement answer)
    {
        float[] screen = [.. answer.GetProperty("screen").EnumerateArray().Select(n => n.GetSingle())];
        return new PageState
        {
            Version = answer.GetProperty("version").GetInt64(),
            File = answer.GetProperty("file").GetString() ?? "",
            Screen = new Vector2(screen[0], screen[1]),
            Draws = DrawReader.Read(answer.GetProperty("draws")),
            Elements = [.. answer.GetProperty("elements").EnumerateArray().Select(Element)],
            Rows = [.. answer.GetProperty("rows").EnumerateArray().Select(Row)],
            Selected = answer.GetProperty("selected").GetInt32(),
            Writes = answer.GetProperty("writes").GetBoolean(),
            Text = answer.GetProperty("text").GetString() ?? "",
            Snippets = [.. answer.GetProperty("snippets").EnumerateArray().Select(s => (s[0].GetString() ?? "", s[1].GetString() ?? ""))],
        };
    }

    private static PageElement Element(JsonElement e)
    {
        float[] box = [.. e.GetProperty("box").EnumerateArray().Select(n => n.GetSingle())];
        bool Flag(string name) => e.GetProperty(name).GetBoolean();
        return new PageElement(new Rect(box[0], box[1], box[2], box[3]), e.GetProperty("parent").GetInt32(), Flag("hidden"), Flag("written"),
            Flag("absolute"), Flag("row"), Flag("bare"));
    }

    /// <summary>Строка списка: тем же видом, что строка «Иерархии» (спрятанный элемент — бледный).</summary>
    private static HierarchyRow Row(JsonElement r)
    {
        int parent = r.GetProperty("parent").GetInt32();
        string above = parent > 0 ? Key(parent) : "";
        return new HierarchyRow(Key(r.GetProperty("index").GetInt32()), r.GetProperty("title").GetString() ?? "", above, !r.GetProperty("hidden").GetBoolean(), false, false, "");
    }

    /// <summary>Ключ строки списка для элемента с этим номером.</summary>
    public static string Key(int index) => index.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Номер элемента по ключу строки; -1 — это не номер.</summary>
    public static int Index(string key) => int.TryParse(key, out int index) ? index : -1;
}
