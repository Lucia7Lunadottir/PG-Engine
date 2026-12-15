using System.Numerics;
using PG.UIElements;

namespace PG.Editor.ProjectFiles;

/// <summary>
/// Файлы «Проекта» справа — плиткой или списком. Сам файлы не трогает: говорит событиями, что сделал человек, а окно
/// (<see cref="ProjectWindow"/>) просит редактор.
/// <para>
/// Щелчок выделяет, когда кнопку отпустили (иначе нельзя было бы потянуть несколько выделенных); Ctrl — добавить или убрать,
/// Shift — от прошлого до этого, рамкой по пустому месту — все, кого она задела. Двойной щелчок — открыть. F2 — переименовать,
/// Delete — удалить, Ctrl+C, X, V — копировать, вырезать, вставить, Ctrl+A — выделить все. Потянули файл — перенос.
/// </para>
/// </summary>
public sealed class FileGrid : ScrollView, IDropTarget
{
    private const float DragStart = 5;          // на сколько точек надо сдвинуть мышь, чтобы щелчок стал перетаскиванием
    private const int DoubleClickMs = 400;
    private const int TileWider = 56, TileTaller = 50;      // плитка больше своей картинки на столько: место под имя в две строки

    private readonly Func<string?, IReadOnlyList<string>, IReadOnlyList<string>, bool> dropped;
    private readonly List<(FileRow Row, VisualElement Element)> items = [];
    private readonly VisualElement band = new();
    private IReadOnlyList<FileRow> files = [];
    private HashSet<string> selected = [];
    private string anchor = "";                 // от какого файла считает Shift и ходят стрелки
    private string renaming = "";
    private bool tiles = true;
    private bool searching;
    private int size = 56;
    private int asked;
    private Press? press;
    private long lastClick;
    private string lastClicked = "";

    /// <summary>Нажатие мыши: на каком файле (пусто — на пустом месте), где и стало ли оно перетаскиванием или рамкой.</summary>
    private sealed class Press(string path, Vector2 at, bool ctrl, bool shift)
    {
        public readonly string Path = path;
        public readonly Vector2 At = at;
        public readonly bool Ctrl = ctrl;
        public readonly bool Shift = shift;
        public bool Dragging;
    }

    /// <param name="dropped">Что делать с брошенным снаружи: (папка под мышью или null — открытая папка, объекты сцены, файлы) → взяли ли.</param>
    public FileGrid(Func<string?, IReadOnlyList<string>, IReadOnlyList<string>, bool> dropped)
    {
        this.dropped = dropped;
        AddToClassList("pj-files");
        band.AddToClassList("pj-band");
        RegisterCallback<PointerDownEvent>(e => { if (e.button == 0) Down(e.position, e.ctrlKey, e.shiftKey); });
        RegisterCallback<PointerMoveEvent>(e => { if (e.pressed) Move(e.position); });
        RegisterCallback<PointerUpEvent>(e => Up(e.position));
        RegisterCallback<ContextClickEvent>(e => Context(e.position));
        RegisterCallback<KeyDownEvent>(e => Key(e.key, e.ctrlKey));
    }

    /// <summary>Выделили файлы; второе — по какому щёлкнули (null — выделение поменялось без щелчка: рамка, Ctrl+A).</summary>
    public event Action<IReadOnlyList<string>, string?>? Selected;

    /// <summary>Двойной щелчок или Enter: открыть.</summary>
    public event Action<string>? Opened;

    /// <summary>Переименовали: файл и новое имя.</summary>
    public event Action<string, string>? Renamed;

    /// <summary>Поле имени закрыли: приняли, отменили — всё равно.</summary>
    public event Action? RenameEnded;

    /// <summary>Правая кнопка: файл под мышью (null — пустое место) и где показать меню.</summary>
    public event Action<string?, Vector2>? MenuWanted;

    /// <summary>Файлы тянут: кого и где сейчас мышь (на странице окна).</summary>
    public event Action<IReadOnlyList<string>, Vector2>? Dragged;

    /// <summary>Файлы отпустили: кого и где.</summary>
    public event Action<IReadOnlyList<string>, Vector2>? Dropped;

    /// <summary>Клавиша действия над выделенным: delete, copy, cut, paste.</summary>
    public event Action<string>? ActionWanted;

    /// <summary>Что выделено сейчас.</summary>
    public IReadOnlyCollection<string> Selection => selected;

    /// <summary>Какой файл сейчас переименовывается (пусто — никакой).</summary>
    public string Renaming => renaming;

    /// <summary>Файлы, как они показаны.</summary>
    public IReadOnlyList<FileRow> Files => files;

    public bool Drop(IReadOnlyList<string> entities, IReadOnlyList<string> dropFiles) => dropped(null, entities, dropFiles);

    /// <summary>Показать файлы. Пока они те же, меняется только выделение: плитки не строятся заново под мышью.</summary>
    public void Show(ProjectState state)
    {
        bool list = !state.Tiles || state.Search.Length > 0;         // поиск по всему проекту — всегда списком: видно, где файл лежит
        bool same = files.SequenceEqual(state.Files) && tiles == !list && size == state.Size && searching == state.Search.Length > 0;
        (files, tiles, size, searching) = (state.Files, !list, state.Size, state.Search.Length > 0);
        if (renaming.Length > 0 && same) return;                     // печатают имя: ничего не трогаем
        renaming = "";
        selected = [.. state.Selected];
        if (!selected.Contains(anchor)) anchor = state.Selected.Count > 0 ? state.Selected[^1] : "";
        if (!same) Rebuild();
        else Restyle();
        if (state.Asked == asked) return;
        asked = state.Asked;                                         // файл просили показать или назвать
        if (state.Rename.Length > 0) Rename(state.Rename, state.Fresh);
        else if (anchor.Length > 0) Element(anchor)?.ScrollIntoView();
    }

    private VisualElement? Element(string path) => items.FirstOrDefault(i => i.Row.Path == path).Element;

    private void Rebuild()
    {
        Clear();
        items.Clear();
        EnableInClassList("pj-tiles", tiles);
        foreach (var file in files)
        {
            var element = tiles ? Tile(file) : Line(file);
            element.EnableInClassList("pj-on", selected.Contains(file.Path));
            items.Add((file, element));
            Add(element);
        }
        band.style.display = DisplayStyle.None;
        Add(band);
    }

    private void Restyle()
    {
        foreach (var (row, element) in items)
            element.EnableInClassList("pj-on", selected.Contains(row.Path));
    }

    /// <summary>Папка — место, куда можно бросить файлы снаружи; файл — обычный элемент.</summary>
    private VisualElement Holder(FileRow file) =>
        file.IsFolder ? new DropPlace(file.Path, (folder, entities, dropFiles) => dropped(folder, entities, dropFiles)) : new VisualElement();

    private VisualElement Tile(FileRow file)
    {
        var tile = Holder(file);
        tile.AddToClassList("pj-tile");
        tile.style.width = size + TileWider;
        tile.style.height = size + TileTaller;
        var picture = new Image { source = file.Icon };
        picture.AddToClassList("pj-tile-picture");
        picture.style.width = size;
        picture.style.height = size;
        var name = new Label(file.Name);
        name.AddToClassList("pj-name");
        tile.Add(picture);
        tile.Add(name);
        return tile;
    }

    private VisualElement Line(FileRow file)
    {
        var row = Holder(file);
        row.AddToClassList("pj-line");
        row.style.flexDirection = FlexDirection.Row;
        row.style.alignItems = Align.Center;
        var picture = new Image { source = file.Icon };
        picture.AddToClassList("pj-line-picture");
        var name = new Label(file.Name);
        name.AddToClassList("pj-name");
        row.Add(picture);
        row.Add(name);
        if (searching)
        {
            var where = new Label(file.Where);
            where.AddToClassList("pj-line-where");
            row.Add(where);
        }
        return row;
    }

    // --- переименование ------------------------------------------------------------------------------

    /// <summary>
    /// Вместо имени — поле ввода. Enter или щелчок мимо — принять, Escape — оставить как было.
    /// empty — файл только что создан: поле пустое, прежнее имя — серой подсказкой; печатать можно сразу, а не стирать
    /// «Новая папка» (выделить текст в поле PG UI пока нельзя). Ничего не напечатали — имя остаётся.
    /// </summary>
    public void Rename(string path, bool empty = false)
    {
        var item = items.FirstOrDefault(i => i.Row.Path == path);
        if (item.Element is null || renaming.Length > 0) return;
        renaming = path;
        item.Element.Q<Label>(className: "pj-name")?.RemoveFromHierarchy();
        string shown = item.Row.IsFolder ? item.Row.Full : System.IO.Path.GetFileNameWithoutExtension(item.Row.Full);     // расширение само не потеряется
        var field = new TextField { value = empty ? "" : shown, placeholder = shown };
        field.AddToClassList("pj-rename");
        field.RegisterCallback<FocusOutEvent>(e => EndRename(item.Row, shown, field.value, e.cancelled));
        if (tiles) item.Element.Add(field);
        else item.Element.Insert(1, field);
        item.Element.ScrollIntoView();
        field.Focus();
    }

    private void EndRename(FileRow row, string before, string name, bool cancelled)
    {
        if (renaming != row.Path) return;
        renaming = "";
        string clean = name.Trim();
        if (!cancelled && clean.Length > 0 && clean != before) Renamed?.Invoke(row.Path, clean);
        RenameEnded?.Invoke();
    }

    // --- мышь ----------------------------------------------------------------------------------------

    /// <summary>Точка страницы → точка среди файлов: они лежат в списке без учёта прокрутки.</summary>
    private Vector2 Inside(Vector2 page) => page with { Y = page.Y + Node.Scroll };

    /// <summary>Файл под точкой страницы; null — пустое место.</summary>
    public FileRow? FileAt(Vector2 page)
    {
        if (!layout.Contains(page)) return null;
        var at = Inside(page);
        foreach (var (row, element) in items)
            if (element.layout.Contains(at)) return row;
        return null;
    }

    /// <summary>Папка под точкой: плитка папки — она сама; пустое место среди файлов — пустая строка («открытая папка»); мимо — null.</summary>
    public string? FolderAt(Vector2 page)
    {
        if (!layout.Contains(page)) return null;
        return FileAt(page) is { IsFolder: true } folder ? folder.Path : "";
    }

    /// <summary>Обвести папку, на которую сейчас бросят перетаскиваемое; null — убрать рамку.</summary>
    public void Mark(string? folder)
    {
        foreach (var (row, element) in items)
            element.EnableInClassList("pj-drop", folder is not null && row.IsFolder && row.Path == folder);
    }

    private void Down(Vector2 at, bool ctrl, bool shift)
    {
        if (renaming.Length > 0) return;                // щелчок мимо поля сам закончит переименование
        press = new Press(FileAt(at)?.Path ?? "", at, ctrl, shift);
    }

    private void Move(Vector2 at)
    {
        if (press is not { } p) return;
        if (!p.Dragging && Vector2.Distance(at, p.At) < DragStart) return;
        p.Dragging = true;
        if (p.Path.Length > 0) Dragged?.Invoke(Carried(p), at);
        else Frame(p.At, at);
    }

    /// <summary>Кого несут: выделенные, а если тянут невыделенный файл — только его.</summary>
    private List<string> Carried(Press p) => selected.Contains(p.Path) ? [.. files.Where(f => selected.Contains(f.Path)).Select(f => f.Path)] : [p.Path];

    /// <summary>Рамка по пустому месту: выделить всех, кого она задела.</summary>
    private void Frame(Vector2 from, Vector2 to)
    {
        var (a, b) = (Inside(Vector2.Min(from, to)), Inside(Vector2.Max(from, to)));
        band.style.display = DisplayStyle.Flex;
        band.style.left = a.X - layout.x;
        band.style.top = a.Y - layout.y;
        band.style.width = b.X - a.X;
        band.style.height = b.Y - a.Y;
        selected = [.. items.Where(i => i.Element.layout.x < b.X && i.Element.layout.xMax > a.X && i.Element.layout.y < b.Y && i.Element.layout.yMax > a.Y).Select(i => i.Row.Path)];
        Restyle();
    }

    private void Up(Vector2 at)
    {
        var p = press;
        press = null;
        if (p is null) return;
        if (p.Dragging && p.Path.Length > 0)
        {
            Dropped?.Invoke(Carried(p), at);
            return;
        }
        if (p.Dragging)                                 // рамка
        {
            band.style.display = DisplayStyle.None;
            Choose([.. files.Where(f => selected.Contains(f.Path)).Select(f => f.Path)], null);
            return;
        }
        if (p.Path.Length == 0)
        {
            if (selected.Count > 0) Choose([], null);   // по пустому месту — снять выделение
            return;
        }
        if (FileAt(at)?.Path != p.Path) return;         // отпустили на другом файле — не щелчок
        Click(p.Path, p.Ctrl, p.Shift);
    }

    private void Click(string path, bool ctrl, bool shift)
    {
        long now = Environment.TickCount64;
        bool twice = !ctrl && !shift && path == lastClicked && now - lastClick <= DoubleClickMs;
        (lastClick, lastClicked) = (twice ? 0 : now, path);
        if (twice)
        {
            Opened?.Invoke(path);
            return;
        }
        if (shift && anchor.Length > 0) Choose(Between(anchor, path), path, keepAnchor: true);
        else if (ctrl) Choose(selected.Contains(path) ? [.. selected.Where(s => s != path)] : [.. selected, path], path);
        else Choose([path], path);
    }

    /// <summary>Файлы от одного до другого по порядку показа, включая оба.</summary>
    private List<string> Between(string a, string b)
    {
        var all = files.Select(f => f.Path).ToList();
        int from = all.IndexOf(a), to = all.IndexOf(b);
        if (from < 0 || to < 0) return [b];
        return all.GetRange(Math.Min(from, to), Math.Abs(to - from) + 1);
    }

    private void Choose(List<string> paths, string? clicked, bool keepAnchor = false)
    {
        selected = [.. paths];
        if (!keepAnchor) anchor = clicked ?? (paths.Count > 0 ? paths[^1] : "");
        Restyle();
        Selected?.Invoke(paths, clicked);
    }

    private void Context(Vector2 at)
    {
        var file = FileAt(at);
        if (file is not null && !selected.Contains(file.Path)) Choose([file.Path], null);       // меню — для того, что под мышью
        MenuWanted?.Invoke(file?.Path, at);
    }

    // --- клавиши -------------------------------------------------------------------------------------

    private void Key(string key, bool ctrl)
    {
        if (renaming.Length > 0) return;
        int at = files.ToList().FindIndex(f => f.Path == anchor);
        switch (key)
        {
            case "Delete" when selected.Count > 0: ActionWanted?.Invoke("delete"); break;
            case "c" or "с" when ctrl: ActionWanted?.Invoke("copy"); break;
            case "x" or "ч" when ctrl: ActionWanted?.Invoke("cut"); break;
            case "v" or "м" when ctrl: ActionWanted?.Invoke("paste"); break;
            case "a" or "ф" when ctrl: Choose([.. files.Select(f => f.Path)], null); break;
            case "F2" when at >= 0: Rename(anchor); break;
            case "Enter" when at >= 0: Opened?.Invoke(anchor); break;
            case "Left" or "Up": Step(at, key == "Left" ? -1 : -Columns()); break;
            case "Right" or "Down": Step(at, key == "Right" ? 1 : Columns()); break;
        }
    }

    /// <summary>Сколько плиток в ряду (в списке — одна): на столько шагают стрелки вверх и вниз.</summary>
    private int Columns()
    {
        if (!tiles || items.Count == 0) return 1;
        float top = items[0].Element.layout.y;
        return Math.Max(1, items.TakeWhile(i => MathF.Abs(i.Element.layout.y - top) < 1).Count());
    }

    private void Step(int at, int by)
    {
        if (files.Count == 0) return;
        int next = at < 0 ? 0 : Math.Clamp(at + by, 0, files.Count - 1);
        Choose([files[next].Path], files[next].Path);
        Element(files[next].Path)?.ScrollIntoView();
    }
}
