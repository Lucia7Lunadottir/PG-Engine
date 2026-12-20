using System.Numerics;
using System.Text.Json;
using PG.Editor.ProjectFiles;
using PG.Pages;
using PG.UIElements;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>
/// Окно «Проект» на C#: чтение ответа редактора, дерево папок, файлы плиткой и списком — выделение (щелчок, Ctrl, Shift,
/// рамка, Ctrl+A), двойной щелчок, переименование, клавиши, перетаскивание.
/// </summary>
public sealed class ProjectFilesTests
{
    private sealed class Ruler : IUiMeasure
    {
        public float Advance(char letter, float size, bool bold, string font) => size / 2;

        public Vector2 Picture(string name) => default;
    }

    private static readonly Vector2 Size = new(600, 400);

    private static ProjectState State(bool tiles = true, string search = "", string selected = "[]", string rename = "", int asked = 0, int extra = 0)
    {
        var files = new List<string>
        {
            """{"path": "Models", "name": "Models", "full": "Models", "dir": true, "icon": "folder.png", "where": ""}""",
            """{"path": "Red.pgmat", "name": "Red", "full": "Red.pgmat", "dir": false, "icon": "red.png", "where": ""}""",
            """{"path": "Sky.png", "name": "Sky.png", "full": "Sky.png", "dir": false, "icon": "sky.png", "where": ""}""",
            """{"path": "Wall.png", "name": "Wall.png", "full": "Wall.png", "dir": false, "icon": "wall.png", "where": ""}""",
        };
        for (int i = 0; i < extra; i++)
            files.Add("{\"path\": \"F" + i + ".txt\", \"name\": \"F" + i + ".txt\", \"full\": \"F" + i + ".txt\", \"dir\": false, \"icon\": \"f.png\", \"where\": \"\"}");
        string json = """
            {"root": "Game", "folder": "", "where": "Game", "up": false, "search": "SEARCH", "sort": "name", "tiles": TILES, "size": 56,
             "tree": [{"path": "", "name": "Game", "depth": 0, "open": true, "kids": true, "icon": "f.png"},
                      {"path": "Models", "name": "Models", "depth": 1, "open": false, "kids": true, "icon": "f.png"}],
             "files": [FILES], "selected": SELECTED, "rename": "RENAME", "asked": ASKED}
            """.Replace("SEARCH", search).Replace("TILES", tiles ? "true" : "false").Replace("FILES", string.Join(",", files))
            .Replace("SELECTED", selected).Replace("RENAME", rename).Replace("ASKED", asked.ToString());
        return ProjectState.Read(JsonDocument.Parse(json).RootElement);
    }

    private static UiDocument Opened(VisualElement element)
    {
        var page = new UiDocument(HtmlReader.Read($"<style>{EditorStyle.Css}</style>", _ => null), new Ruler());
        var holder = new VisualElement();           // у элементов окна — точные края внутри своего места
        holder.style.width = Size.X;
        holder.style.height = Size.Y;
        holder.style.position = Position.Relative;
        VisualElement.Of(page.Root).Add(holder);
        holder.Add(element);
        page.Draw(Size);
        return page;
    }

    private static (UiDocument Page, FileGrid Grid, List<string> Said) Grid(ProjectState state)
    {
        var said = new List<string>();
        var grid = new FileGrid((folder, entities, files) =>
        {
            said.Add($"drop {folder ?? "(open)"} {string.Join(",", files)}{string.Join(",", entities)}");
            return true;
        });
        grid.style.left = 0;
        var page = Opened(grid);
        grid.Selected += (paths, clicked) => said.Add($"select {string.Join(",", paths)} / {clicked ?? "-"}");
        grid.Opened += path => said.Add($"open {path}");
        grid.Renamed += (path, name) => said.Add($"rename {path} -> {name}");
        grid.RenameEnded += () => said.Add("named");
        grid.ActionWanted += action => said.Add(action);
        grid.MenuWanted += (path, _) => said.Add($"menu {path ?? "(empty)"}");
        grid.Dragged += (paths, at) => said.Add($"drag {string.Join(",", paths)}");
        grid.Dropped += (paths, at) => said.Add($"put {string.Join(",", paths)} on {grid.FolderAt(at) ?? "(outside)"}");
        grid.Show(state);
        page.Draw(Size);
        return (page, grid, said);
    }

    private static VisualElement Item(FileGrid grid, int index) => grid.Query<VisualElement>().Where(e => e.ClassListContains("pj-tile") || e.ClassListContains("pj-line")).ElementAt(index);

    private static Vector2 Middle(VisualElement element) => new(element.layout.x + element.layout.width / 2, element.layout.y + element.layout.height / 2);

    private static void Click(UiDocument page, Vector2 at, bool ctrl = false, bool shift = false)
    {
        page.Modifiers(ctrl, shift, false);
        page.Mouse(at, false);
        page.Mouse(at, true);
        page.Mouse(at, false);
        page.Modifiers(false, false, false);
        page.Draw(Size);
    }

    [Fact]
    public void StateIsReadAsTheEditorSendsIt()
    {
        var state = State(selected: """["Sky.png"]""");
        Assert.Equal(("Game", "", "Game", false), (state.Root, state.Folder, state.Where, state.CanUp));
        Assert.Equal(["", "Models"], state.Tree.Select(f => f.Path));
        Assert.True(state.Files[0].IsFolder && !state.Files[1].IsFolder);
        Assert.Equal(("Red", "Red.pgmat"), (state.Files[1].Name, state.Files[1].Full));       // своё расширение не показано
        Assert.Equal(["Sky.png"], state.Selected);
        var menu = MenuItem.Read(JsonDocument.Parse("""
            [{"title": "Шейдер", "do": "", "arg": "", "on": true, "items": [{"title": "Кодом", "do": "shader_code", "arg": "", "on": true, "items": []}]},
             {"title": "", "do": "", "arg": "", "on": true, "items": []}, {"title": "Вставить", "do": "paste", "arg": "", "on": false, "items": []}]
            """).RootElement);
        Assert.Equal("shader_code", menu[0].Items[0].Do);
        Assert.True(menu[1].Title.Length == 0 && !menu[2].Enabled);
    }

    [Fact]
    public void ClicksSelectWithCtrlAndShiftAndTwiceOpens()
    {
        var (page, grid, said) = Grid(State());
        Click(page, Middle(Item(grid, 1)));
        Assert.Equal(["select Red.pgmat / Red.pgmat"], said);
        Click(page, Middle(Item(grid, 3)), shift: true);                 // от прошлого до этого
        Assert.Equal("select Red.pgmat,Sky.png,Wall.png / Wall.png", said[^1]);
        Click(page, Middle(Item(grid, 2)), ctrl: true);                  // убрать один
        Assert.Equal("select Red.pgmat,Wall.png / Sky.png", said[^1]);
        Assert.True(Item(grid, 1).ClassListContains("pj-on") && !Item(grid, 2).ClassListContains("pj-on"));
        said.Clear();
        Click(page, Middle(Item(grid, 0)));
        Click(page, Middle(Item(grid, 0)));                              // дважды — открыть
        Assert.Equal(["select Models / Models", "open Models"], said);
        Click(page, new Vector2(Size.X - 20, Size.Y - 20));              // по пустому месту — снять выделение
        Assert.Equal("select  / -", said[^1]);
        page.Context(Middle(Item(grid, 2)));                             // меню — для того, что под мышью
        Assert.Equal(["select Sky.png / -", "menu Sky.png"], said.TakeLast(2));
        page.Context(new Vector2(Size.X - 20, Size.Y - 20));
        Assert.Equal("menu (empty)", said[^1]);
    }

    [Fact]
    public void SameFilesKeepTheirTilesAndListShowsWhereWhenSearching()
    {
        var (page, grid, _) = Grid(State());
        var first = Item(grid, 1);
        Assert.True(first.ClassListContains("pj-tile"));
        grid.Show(State(selected: """["Red.pgmat"]"""));
        Assert.Same(first, Item(grid, 1));                               // те же файлы: только подсветка
        Assert.True(first.ClassListContains("pj-on"));
        grid.Show(State(tiles: false));
        page.Draw(Size);
        Assert.True(Item(grid, 1).ClassListContains("pj-line"));
        Assert.Null(Item(grid, 1).Q<Label>(className: "pj-line-where"));
        grid.Show(State(search: "re"));                                  // поиск по всему проекту — списком и с папкой файла
        Assert.NotNull(Item(grid, 1).Q<Label>(className: "pj-line-where"));
        // плитки стоят рядами: первая строка заполнена, потом вторая
        var (wide, tiles, _) = Grid(State(extra: 12));
        float top = Item(tiles, 0).layout.y;
        int inRow = Enumerable.Range(0, 16).Count(i => MathF.Abs(Item(tiles, i).layout.y - top) < 1);
        Assert.True(inRow is > 1 and < 16, $"в первом ряду {inRow} плиток из 16");
        Assert.True(Item(tiles, inRow).layout.y > top && MathF.Abs(Item(tiles, inRow).layout.x - Item(tiles, 0).layout.x) < 1);
        _ = wide;
    }

    [Fact]
    public void RenameShowsTheNameWithoutExtensionAndTells()
    {
        var (page, grid, said) = Grid(State(selected: """["Sky.png"]""", rename: "Sky.png", asked: 1));        // редактор просит назвать новый файл
        Assert.Equal("Sky.png", grid.Renaming);
        var field = grid.Q<TextField>(className: "pj-rename")!;
        Assert.Equal("Sky", field.value);                                // расширение само не потеряется
        grid.Show(State(selected: """["Sky.png"]""", rename: "Sky.png", asked: 1));
        Assert.Same(field, grid.Q<TextField>(className: "pj-rename"));   // пока печатают, поле не трогаем
        page.Draw(Size);
        page.Type("2");
        page.Key("Enter");
        page.Draw(Size);
        Assert.Equal(["rename Sky.png -> Sky2", "named"], said);
        Assert.Equal("", grid.Renaming);
        said.Clear();
        Click(page, Middle(Item(grid, 0)));
        page.Mouse(Middle(Item(grid, 0)), false);
        page.Key("F2");                                                  // F2 — переименовать выбранное; папка — с полным именем
        page.Draw(Size);
        Assert.Equal("Models", grid.Q<TextField>(className: "pj-rename")!.value);
        page.Key("Escape");
        page.Draw(Size);
        Assert.Equal("named", said[^1]);
        Assert.DoesNotContain(said, s => s.StartsWith("rename", StringComparison.Ordinal));
    }

    [Fact]
    public void KeysActOnTheSelection()
    {
        var (page, grid, said) = Grid(State(selected: """["Red.pgmat"]"""));
        page.Mouse(Middle(Item(grid, 1)), false);                        // клавиши — тому окну, над которым мышь
        page.Key("Delete");
        page.Modifiers(true, false, false);
        foreach (string key in new[] { "c", "x", "v", "a" }) page.Key(key);
        page.Modifiers(false, false, false);
        Assert.Equal(["delete", "copy", "cut", "paste", "select Models,Red.pgmat,Sky.png,Wall.png / -"], said);      // Ctrl+A — все файлы папки
        said.Clear();
        page.Key("c");                                                   // без Ctrl буква — не действие
        Assert.Empty(said);
        grid.Show(State(selected: """["Red.pgmat"]"""));
        page.Key("Right");
        Assert.Equal("select Sky.png / Sky.png", said[^1]);
        page.Key("Enter");
        Assert.Equal("open Sky.png", said[^1]);
    }

    [Fact]
    public void DraggingCarriesTheSelectionAndAFrameSelects()
    {
        var (page, grid, said) = Grid(State(selected: """["Red.pgmat", "Sky.png"]"""));
        var from = Middle(Item(grid, 1));
        var folder = Middle(Item(grid, 0));
        page.Mouse(from, false);
        page.Mouse(from, true);
        page.Mouse(from + new Vector2(2, 0), true);                      // чуть сдвинули — ещё щелчок
        Assert.Empty(said);
        page.Mouse(folder, true);
        Assert.Equal("drag Red.pgmat,Sky.png", said[^1]);                // несут всё выделенное
        Assert.Equal("Models", grid.FolderAt(folder));
        grid.Mark("Models");
        Assert.True(Item(grid, 0).ClassListContains("pj-drop"));         // папка под перетаскиваемым обведена
        page.Mouse(folder, false);
        Assert.Equal("put Red.pgmat,Sky.png on Models", said[^1]);
        Assert.DoesNotContain(said, s => s.StartsWith("select", StringComparison.Ordinal));      // перетаскивание — не щелчок
        said.Clear();
        var wall = Middle(Item(grid, 3));                                // тянут невыделенный файл — только его
        page.Mouse(wall, true);
        page.Mouse(wall + new Vector2(30, 0), true);
        page.Mouse(wall + new Vector2(30, 0), false);
        Assert.Equal("drag Wall.png", said[0]);
        said.Clear();
        var corner = new Vector2(Size.X - 10, Size.Y - 10);              // рамка от пустого места: все, кого задела
        page.Mouse(corner, true);
        page.Mouse(Middle(Item(grid, 2)), true);
        Assert.True(Item(grid, 3).ClassListContains("pj-on") && !Item(grid, 0).ClassListContains("pj-on"));      // подсветка — сразу, пока тянут
        page.Mouse(Middle(Item(grid, 2)), false);
        Assert.StartsWith("select ", said[^1]);
        Assert.Contains("Sky.png", said[^1]);
        Assert.Contains("Wall.png", said[^1]);
        Assert.EndsWith("/ -", said[^1]);
    }

    [Fact]
    public void FolderTreeEntersTogglesAndMarks()
    {
        var dropped = new List<string>();
        var tree = new FolderTree((folder, entities, files) =>
        {
            dropped.Add($"{folder}: {string.Join(",", files)}");
            return true;
        });
        var page = Opened(tree);
        var said = new List<string>();
        tree.Entered += path => said.Add($"enter {path}");
        tree.Toggled += path => said.Add($"toggle {path}");
        var state = State();
        tree.Show(state.Tree, "");
        page.Draw(Size);
        var rows = tree.Query<DropPlace>().ToList();
        Assert.Equal(["", "Models"], rows.Select(r => r.Folder));
        Assert.True(rows[0].ClassListContains("pj-on") && !rows[1].ClassListContains("pj-on"));      // открытая папка подсвечена
        Click(page, Middle(rows[1].Q<Label>(className: "pj-tree-name")!));
        Click(page, Middle(rows[1].Q<Label>(className: "pj-arrow")!));
        Assert.Equal(["enter Models", "toggle Models"], said);
        Assert.Equal("Models", tree.FolderAt(Middle(rows[1])));
        Assert.Null(tree.FolderAt(new Vector2(Size.X - 5, Size.Y - 5)));
        tree.Mark("Models");
        Assert.True(rows[1].ClassListContains("pj-drop"));
        tree.Show(state.Tree, "Models");
        Assert.Same(rows[1], tree.Query<DropPlace>().ElementAt(1));      // те же папки: строки те же
        Assert.True(rows[1].Drop([], ["/tmp/a.png"]));                   // бросили файл снаружи на папку
        Assert.Equal(["Models: /tmp/a.png"], dropped);
    }

    /// <summary>Её 20.12: «скролл вниз, клик — выделение не работает, будто зона сместилась». Прокрутку считали дважды.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ScrolledFilesAreHitWhereTheyAreSeen(bool tiles)
    {
        var (page, grid, said) = Grid(State(tiles, extra: 60));
        page.Wheel(new Vector2(300, 200), -5);
        page.Draw(Size);
        Assert.True(grid.scrollOffset > 200);
        var seen = Enumerable.Range(0, grid.Files.Count).Where(i => Item(grid, i).layout.y > 10 && Item(grid, i).layout.yMax < Size.Y - 10).ToList();
        Assert.True(seen.Count > 3);
        foreach (int index in new[] { seen[0], seen[^1] })
        {
            string path = grid.Files[index].Path;
            Click(page, Middle(Item(grid, index)));
            Assert.Equal($"select {path} / {path}", said[^1]);
            Assert.True(Item(grid, index).ClassListContains("pj-on"));
            page.Context(Middle(Item(grid, index)));
            Assert.Equal($"menu {path}", said[^1]);
        }
    }

    [Fact]
    public void FrameOverScrolledFilesSelectsWhatItTouches()
    {
        var (page, grid, said) = Grid(State(extra: 60));
        page.Wheel(new Vector2(300, 200), -100);                         // до самого низа: в последнем ряду есть пустое место
        page.Draw(Size);
        int last = grid.Files.Count - 1;
        var from = new Vector2(Size.X - 20, Middle(Item(grid, last)).Y);
        var to = Middle(Item(grid, last));
        Assert.True(grid.scrollOffset > 0);
        Assert.Null(grid.FileAt(from));
        page.Mouse(from, false);
        page.Mouse(from, true);
        page.Mouse(to, true);
        page.Draw(Size);
        var band = grid.Query<VisualElement>(className: "pj-band").ElementAt(0);
        Assert.True(MathF.Abs(band.layout.x - to.X) < 2 && MathF.Abs(band.layout.y - to.Y) < 2);      // рамку видно там, где мышь
        page.Mouse(to, false);
        Assert.Equal($"select {grid.Files[last].Path} / -", said[^1]);
    }

    [Fact]
    public void ScrolledFolderTreeFindsTheFolderUnderTheMouse()
    {
        var tree = new FolderTree((_, _, _) => true);
        var page = Opened(tree);
        var folder = State().Tree[1];
        tree.Show([.. Enumerable.Range(0, 60).Select(i => folder with { Path = $"P{i}", Name = $"P{i}" })], "");
        page.Draw(Size);
        page.Wheel(new Vector2(60, 200), -5);
        page.Draw(Size);
        Assert.True(tree.scrollOffset > 200);
        var row = tree.Query<DropPlace>().ToList().First(r => r.layout.y > 50);
        Assert.Equal(row.Folder, tree.FolderAt(Middle(row)));
    }
}
