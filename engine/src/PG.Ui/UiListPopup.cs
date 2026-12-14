using System.Numerics;

namespace PG.Pages;

/// <summary>
/// Раскрытый список у поля &lt;select&gt;, как DropdownField: щелчок по полю открывает строки поверх страницы,
/// щелчок по строке выбирает, мимо — закрывает. Длинный список листается колесом, а если строк много —
/// сверху поиск: что напечатали, по тому и отбирается.
/// </summary>
internal sealed class UiListPopup
{
    public const int Rows = 12;
    private const float Row = 22, Pad = 4;

    private string[] values = [], labels = [], icons = [];
    private int[] shown = [];
    private int first, hover = -1;
    private UiBox box;

    /// <summary>Чей список открыт. null — закрыт.</summary>
    public UiElement? Field { get; private set; }

    public string Filter { get; private set; } = "";

    /// <summary>Растёт при каждой перемене: страницу пора перерисовать.</summary>
    public int Revision { get; private set; }

    private const float Icon = 16;

    /// <summary>Место под значок слева от названия; ноль — у списка значков нет.</summary>
    private float IconRoom => icons.Length > 0 ? Icon + 6 : 0;

    private bool Searching => values.Length > Rows;
    private float Head => Searching ? Row : 0;

    public void Show(UiElement field)
    {
        Field = field;
        values = UiControls.Options(field);
        labels = UiControls.Labels(field);
        icons = UiControls.Icons(field);
        Filter = "";
        Refilter();
        int now = Array.IndexOf(values, field.Get("value"));
        first = Math.Clamp(now - Rows / 2, 0, Math.Max(0, shown.Length - Rows));
        hover = now;
        Revision++;
    }

    public void Close()
    {
        if (Field is null) return;
        Field = null;
        Revision++;
    }

    private void Refilter()
    {
        shown = [.. Enumerable.Range(0, values.Length).Where(i => Filter.Length == 0 || labels[i].Contains(Filter, StringComparison.OrdinalIgnoreCase) || values[i].Contains(Filter, StringComparison.OrdinalIgnoreCase))];
        first = 0;
        if (Filter.Length > 0) hover = shown.Length > 0 ? shown[0] : -1;
    }

    public bool Has(Vector2 at) => Field is not null && box.Has(at);

    private int RowAt(Vector2 at)
    {
        if (!Has(at) || at.Y < box.Y + Pad + Head) return -1;
        int row = first + (int)((at.Y - box.Y - Pad - Head) / Row);
        return row < shown.Length ? shown[row] : -1;
    }

    public void Hover(Vector2 at)
    {
        int now = RowAt(at);
        if (now == hover || now < 0) return;
        hover = now;
        Revision++;
    }

    /// <summary>Что выбрали щелчком в точке. null — мимо строк.</summary>
    public string? Pick(Vector2 at) => RowAt(at) is >= 0 and var i ? values[i] : null;

    public void Scroll(float notches)
    {
        int before = first;
        first = Math.Clamp(first - (int)MathF.Round(notches * 3), 0, Math.Max(0, shown.Length - Rows));
        if (first != before) Revision++;
    }

    public void Type(string text)
    {
        if (!Searching) return;
        Filter += new string([.. text.Where(c => !char.IsControl(c))]);
        Refilter();
        Revision++;
    }

    /// <summary>Клавиша. Возвращает выбранное значение, если нажали Enter.</summary>
    public string? Key(string key)
    {
        switch (key)
        {
            case "Escape":
                Close();
                return null;
            case "Enter":
                return hover >= 0 ? values[hover] : null;
            case "Backspace" when Filter.Length > 0:
                Filter = Filter[..^1];
                Refilter();
                break;
            case "Up" or "Down" when shown.Length > 0:
                int at = Math.Clamp(Array.IndexOf(shown, hover) + (key == "Up" ? -1 : 1), 0, shown.Length - 1);
                hover = shown[at];
                first = Math.Clamp(first, at - Rows + 1, at);
                break;
            default:
                return null;
        }
        Revision++;
        return null;
    }

    /// <summary>Нарисовать поверх всего, у поля: ниже него, а если не влезает — выше.</summary>
    public void Paint(List<UiDraw> draws, Vector2 screen, IUiMeasure measure)
    {
        if (Field is not { } field) return;
        var s = field.Style;
        var f = field.Box;
        float size = s.FontSize, wide = Math.Max(f.Width, 160);
        foreach (var i in shown.Skip(first).Take(Rows))
            wide = Math.Max(wide, Width(labels[i], s, measure) + 3 * Pad + 16 + IconRoom);
        wide = Math.Min(wide, screen.X - 8);
        int rows = Math.Max(1, Math.Min(Rows, shown.Length));
        float high = 2 * Pad + Head + rows * Row;
        float y = f.Bottom + 2 + high <= screen.Y ? f.Bottom + 2 : Math.Max(4, f.Y - 2 - high);
        float x = Math.Clamp(f.X, 4, Math.Max(4, screen.X - wide - 4));
        box = new UiBox(x, y, wide, high);
        var all = new UiBox(0, 0, screen.X, screen.Y);
        var back = s.Background.W > 0 ? s.Background with { W = 1 } : new Vector4(.15f, .15f, .17f, 1);
        var ink = s.Color;
        draws.Add(new UiDraw(new UiBox(x, y + 3, wide, high), all, new Vector4(0, 0, 0, .45f)) { Radius = 6, Soft = 10 });
        draws.Add(new UiDraw(box, all, back) { Radius = 5, Border = 1, BorderColor = ink with { W = .25f } });
        var inside = new UiBox(x + 1, y + Pad, wide - 2, high - 2 * Pad);
        if (Searching)
        {
            var hint = Filter.Length == 0;
            Text(draws, new UiBox(x + 2 * Pad, y + Pad, wide - 4 * Pad, Row), "⌕  " + (hint ? "Поиск" : Filter), s, ink with { W = ink.W * (hint ? .5f : 1) }, inside);
            // курсор ввода: видно, что список ждёт букв (её 15.12: «вводит в поиск, но неочевидно»)
            float caret = x + 2 * Pad + Width("⌕  " + Filter, s, measure) + 1;
            draws.Add(new UiDraw(new UiBox(caret, y + Pad + (Row - size * 1.1f) / 2, 2, size * 1.1f), inside, ink));
            draws.Add(new UiDraw(new UiBox(x + Pad, y + Pad + Row - 1, wide - 2 * Pad, 1), inside, ink with { W = .15f }));
        }
        if (shown.Length == 0)
        {
            Text(draws, new UiBox(x + 2 * Pad, y + Pad + Head, wide - 4 * Pad, Row), "—", s, ink with { W = .5f }, inside);
            return;
        }
        string current = field.Get("value");
        for (int r = 0; r < Rows && first + r < shown.Length; r++)
        {
            int i = shown[first + r];
            var line = new UiBox(x + Pad, y + Pad + Head + r * Row, wide - 2 * Pad, Row);
            if (i == hover) draws.Add(new UiDraw(line, inside, ink with { W = .14f }) { Radius = 3 });
            if (values[i] == current)
                Text(draws, line with { X = line.X + 4, Width = 12 }, "✓", s, ink, inside);
            if (icons.Length > 0 && icons[i].Length > 0)       // значок строки (вид объекта сцены)
                draws.Add(new UiDraw(new UiBox(line.X + 18, line.Y + (Row - Icon) / 2, Icon, Icon), inside, Vector4.One) { Image = icons[i] });
            Text(draws, line with { X = line.X + 18 + IconRoom, Width = line.Width - 22 - IconRoom }, labels[i].Length == 0 ? "—" : labels[i], s, ink, inside);
        }
        if (shown.Length > Rows)                        // где мы в длинном списке
        {
            float track = rows * Row, part = track * Rows / shown.Length, at = track * first / shown.Length;
            draws.Add(new UiDraw(new UiBox(x + wide - Pad - 3, y + Pad + Head + at, 3, part), inside, ink with { W = .35f }) { Radius = 1.5f });
        }
    }

    private static float Width(string text, UiStyle s, IUiMeasure measure) =>
        text.Sum(c => measure.Advance(c, s.FontSize, s.Bold, s.Font));

    private static void Text(List<UiDraw> draws, UiBox line, string text, UiStyle s, Vector4 color, UiBox clip) =>
        draws.Add(new UiDraw(new UiBox(line.X, line.Y + (line.Height - s.FontSize) / 2, line.Width, s.FontSize), clip, color) { Text = text, FontSize = s.FontSize, Font = s.Font });
}
