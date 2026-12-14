using System.Numerics;
using PG.Editor.Texts;
using PG.Pages;
using PG.UIElements;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Окно «Языки» на C#: отбор строк (фильтр и поиск), таблица (выбор, правка на месте, меню, прокрутка), поля справа.</summary>
public sealed class TextsTests
{
    private sealed class Ruler : IUiMeasure
    {
        public float Advance(char letter, float size, bool bold, string font) => size / 2;

        public Vector2 Picture(string name) => default;
    }

    private static readonly Vector2 Size = new(700, 200);

    private static TextsState State(int extra = 0)
    {
        List<string[]> rows = [["play", "Играть", "Play"], ["only", "Только, да", ""], ["twice", "а", "b"], ["twice", "в", "г"], ["long", "две\nстроки", "x"]];
        for (int i = 0; i < extra; i++) rows.Add([$"key{i}", "да", "yes"]);
        return new TextsState([("Data/Main.csv", "Main")], "Data/Main.csv", ["Russian", "English"], rows, ["twice"], -1, 0, ["", "Russian", "English"], "");
    }

    private static (UiDocument Page, TextsTable Table) Opened(TextsState state)
    {
        var page = new UiDocument(HtmlReader.Read($"<style>{EditorStyle.Css}</style>", _ => null), new Ruler());
        var table = new TextsTable();
        table.style.width = Size.X;
        table.style.height = Size.Y;
        VisualElement.Of(page.Root).Add(table);
        page.Draw(Size);
        table.Show(state, TextsRows.Shown(state, TextsFilter.All, ""));
        page.Draw(Size);
        return (page, table);
    }

    /// <summary>Середина ячейки: place — какая по счёту из видимых строк, column — столбец.</summary>
    private static Vector2 Cell(int place, int column) => new(column * TextsTable.Column + 40, TextsTable.RowHeight * (place + 1) + 14);

    private static void Click(UiDocument page, Vector2 at)
    {
        page.Mouse(at, true);
        page.Mouse(at, false);
        page.Draw(Size);
    }

    [Fact]
    public void FilterAndSearchChooseTheRows()
    {
        var state = State();
        Assert.Equal([0, 1, 2, 3, 4], TextsRows.Shown(state, TextsFilter.All, ""));
        Assert.Equal([1], TextsRows.Shown(state, TextsFilter.Missing, ""));
        Assert.Equal([2, 3], TextsRows.Shown(state, TextsFilter.Repeated, ""));
        Assert.Equal([1], TextsRows.Shown(state, TextsFilter.All, " ТОЛЬКО "));        // по переводу, без учёта регистра
        Assert.Equal([0], TextsRows.Shown(state, TextsFilter.All, "play"));            // и по ключу
        Assert.Empty(TextsRows.Shown(state, TextsFilter.Missing, "play"));             // фильтр и поиск вместе
        Assert.Equal(1, state.Missing);
    }

    [Fact]
    public void RowsAreSelectedWithCtrlAndShiftAndAsked()
    {
        var (page, table) = Opened(State());
        var picked = new List<int>();
        var menus = new List<string>();
        table.Picked += picked.Add;
        table.RowMenu += (rows, _) => menus.Add(string.Join(",", rows));
        table.LanguageMenu += (name, _) => menus.Add(name);
        Click(page, Cell(1, 0));
        Assert.Equal([1], table.Selected);
        Assert.Equal([1], picked);
        page.Modifiers(ctrl: false, shift: true, alt: false);
        Click(page, Cell(3, 1));                                           // Shift — от выбранной до этой
        Assert.Equal([1, 2, 3], table.Selected.Order());
        page.Modifiers(ctrl: true, shift: false, alt: false);
        Click(page, Cell(2, 1));                                           // Ctrl по выбранной — убрать
        Assert.Equal([1, 3], table.Selected.Order());
        page.Modifiers(false, false, false);
        page.Context(Cell(3, 0));                                          // правая кнопка по выбранной — меню для всех выбранных
        Assert.Equal("1,3", menus[^1]);
        page.Context(Cell(0, 0));                                          // по невыбранной — выбрать её одну
        Assert.Equal("0", menus[^1]);
        page.Context(new Vector2(TextsTable.Column * 2 + 20, 10));         // по языку в шапке
        Assert.Equal("English", menus[^1]);
        int before = menus.Count;
        page.Context(new Vector2(20, 10));                                 // по «Ключ» в шапке — меню нет: его не удалить
        Assert.Equal(before, menus.Count);
    }

    [Fact]
    public void CellIsEditedInPlaceButNotATextWithLineBreaks()
    {
        var (page, table) = Opened(State());
        var edited = new List<(int, int, string)>();
        table.Edited += (row, column, value) => edited.Add((row, column, value));
        Click(page, Cell(0, 2));
        Click(page, Cell(0, 2));                                           // двойной щелчок
        Assert.Equal((0, 2), table.Editing);
        page.Draw(Size);
        Assert.True(page.Typing);                                          // печатать можно сразу
        page.Type("!");
        table.Redraw();                                                    // таблицу обновили, пока печатают: набранное цело
        page.Key("Enter");
        Assert.Equal([(0, 2, "Play!")], edited);
        Assert.Null(table.Editing);
        Click(page, Cell(1, 1));
        Click(page, Cell(1, 1));
        page.Draw(Size);
        page.Type("x");
        page.Key("Escape");                                                // Escape — оставить как было
        Assert.Single(edited);
        table.Edit(4, 1);                                                  // «две\nстроки»: Enter закончил бы ввод — правят справа
        Assert.Null(table.Editing);
    }

    [Fact]
    public void OnlyVisibleRowsAreDrawnAndTheWheelScrolls()
    {
        var (page, table) = Opened(State(extra: 2000));
        var draws = page.Draw(Size);
        Assert.True(draws.Count < 120, $"элементов: {draws.Count}");       // 2005 строк, а нарисовано — сколько видно
        Assert.Contains(draws, d => d.Text == "play");
        Assert.DoesNotContain(draws, d => d.Text == "key500");
        page.Mouse(new Vector2(300, 100), false);
        page.Wheel(new Vector2(300, 100), -10);                            // колесо вниз
        Assert.DoesNotContain(page.Draw(Size), d => d.Text == "play");
        table.Reveal(505);                                                 // показать строку: прокрутить к ней
        Assert.Contains(page.Draw(Size), d => d.Text == "key500");
        Assert.Contains(page.Draw(Size), d => d.Text == "две ⏎ строки" || d.Text == "key499");
    }

    [Fact]
    public void SideEditorKeepsItsFieldsWhileTheKeyIsTheSame()
    {
        var side = new TextsRowEditor();
        var typed = new List<(int, string)>();
        side.Edited += (column, value) => typed.Add((column, value));
        side.Show(["Russian", "English"], ["only", "Только, да", ""]);
        var english = side.Boxes[1];
        Assert.True(english.multiline);                                    // реплики в несколько строк правят здесь
        english.value = "Yes";
        Assert.Equal([(2, "Yes")], typed);                                 // столбец таблицы: 0 — ключ, 1 — первый язык
        side.Show(["Russian", "English"], ["only", "Только, да", "Yes"]);
        Assert.Same(english, side.Boxes[1]);                               // то же поле: печать не сбивается
        Assert.Single(typed);                                              // показать — не «напечатали»
        side.Show(["Russian", "English"], ["play", "Играть", "Play"]);
        Assert.NotSame(english, side.Boxes[1]);                            // другой ключ — новые поля
        side.Show(["Russian", "English"], null);
        Assert.Empty(side.Boxes);
    }
}
