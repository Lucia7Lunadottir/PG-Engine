using System.Numerics;
using System.Text.Json;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.ProjectFiles;

/// <summary>
/// Окно «Проект» на C#: сверху полоска (<see cref="ProjectBar"/>), слева папки (<see cref="FolderTree"/>), справа файлы
/// плиткой или списком (<see cref="FileGrid"/>).
/// <para>
/// Файлы лежат на диске, и всё, что с ними делают (открыть, переименовать, скопировать, удалить, создать), делает редактор:
/// окно спрашивает project_state и просит командами project_…. Что выделено и какая папка открыта, тоже помнит редактор.
/// </para>
/// </summary>
public sealed class ProjectWindow : EditorWindow
{
    private readonly ProjectBar bar = new();
    private readonly Label none = new();
    private readonly VisualElement body = new();
    private readonly VisualElement ghost = new();       // что несут: картинка файла у курсора (её 15.12: «превью перетаскивания нет»)
    private readonly Image ghostPicture = new();
    private readonly Label ghostCount = new();
    private readonly VisualElement split = new();       // граница между папками и файлами: её тянут мышью
    private FolderTree tree = null!;
    private FileGrid grid = null!;
    private ProjectState state = ProjectState.Empty;
    private PopupMenu? menu;
    private string shape = "";
    private bool carried;                   // перетаскивание ушло за край окна: дальше его ведёт редактор

    public ProjectState State => state;

    public ProjectBar Bar => bar;

    public FolderTree Tree => tree;

    public FileGrid Grid => grid;

    /// <summary>Меню, которое сейчас показано (или показывалось последним).</summary>
    public PopupMenu? Menu => menu;

    private static JsonElement Call(string name, Dictionary<string, object?>? with = null) => ExtensionHost.Current.Bridge.Call(name, with);

    public override void CreateGUI()
    {
        titleContent = "Project";
        EditorWords.Load(["project.none", "project.up", "project.sort", "project.sort_name", "project.sort_type", "project.sort_date", "project.tiles", "hierarchy.search", "project.path_type"]);
        tree = new FolderTree(Brought);
        grid = new FileGrid((folder, entities, files) => Brought(folder ?? state.Folder, entities, files));
        var root = rootVisualElement;
        root.AddToClassList("pj-window");
        none.text = EditorWords.Of("project.none");
        none.AddToClassList("pj-none");
        body.AddToClassList("pj-body");
        body.Add(tree);
        body.Add(grid);
        split.AddToClassList("pj-split");
        split.RegisterCallback<PointerMoveEvent>(e => { if (e.pressed) Widen(e.position.X - body.layout.x); });
        body.Add(split);
        Widen(FoldersWide);
        root.Add(none);
        root.Add(bar);
        root.Add(body);
        ghost.AddToClassList("pj-ghost");
        ghost.style.display = DisplayStyle.None;
        ghostCount.AddToClassList("pj-ghost-count");
        ghost.Add(ghostPicture);
        ghost.Add(ghostCount);
        root.Add(ghost);
        bar.UpWanted += () => Do("project_enter", new() { ["path"] = Parent(state.Folder) });
        bar.Changed += (what, value) => Do("project_look", new() { [what] = value });
        bar.Path.Entered += path =>
        {
            Call("project_enter", new() { ["path"] = path });       // нет такой папки — ошибка уходит в строку пути, она краснеет
            Load();
        };
        tree.Entered += path => Do("project_enter", new() { ["path"] = path });
        tree.Toggled += path => Do("project_toggle", new() { ["path"] = path });
        tree.MenuWanted += ShowMenu;
        grid.Selected += (paths, clicked) => Do("project_select", new() { ["paths"] = paths.ToArray(), ["clicked"] = clicked });
        grid.Opened += path => Do("project_open", new() { ["path"] = path });
        grid.Renamed += (path, name) => Do("project_rename", new() { ["path"] = path, ["name"] = name });
        grid.RenameEnded += () => Do("project_named", []);
        grid.MenuWanted += ShowMenu;
        grid.ActionWanted += action => Do("project_do", new() { ["do"] = action });
        grid.Dragged += Carry;
        grid.Dropped += Put;
        Load();
    }

    public override void OnHierarchyChange() => Load();

    private const float FoldersWide = 190, Narrowest = 110, Widest = 520;

    /// <summary>Ширина колонки папок: файлы начинаются сразу за ней.</summary>
    public float TreeWidth { get; private set; }

    /// <summary>Потянули границу: колонка папок шире или уже, в разумных пределах.</summary>
    public void Widen(float width)
    {
        TreeWidth = Math.Clamp(width, Narrowest, Widest);
        tree.style.width = TreeWidth;
        grid.style.left = TreeWidth;
        split.style.left = TreeWidth - 3;
    }

    /// <summary>Папка выше: «Models/Trees» → «Models», «Models» → сама папка проекта.</summary>
    private static string Parent(string folder) => folder.Contains('/') ? folder[..folder.LastIndexOf('/')] : "";

    private void Load()
    {
        JsonElement answer;
        try
        {
            answer = Call("project_state");
        }
        catch (EditorException)
        {
            return;
        }
        string raw = answer.GetRawText();
        if (raw == shape) return;
        shape = raw;
        state = ProjectState.Read(answer);
        bool open = state.Root.Length > 0;
        none.style.display = open ? DisplayStyle.None : DisplayStyle.Flex;       // без проекта — подсказка вместо всего
        bar.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
        body.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
        bar.Show(state);
        tree.Show(state.Tree, state.Folder);
        grid.Show(state);
    }

    private void Do(string name, Dictionary<string, object?> with)
    {
        try
        {
            Call(name, with);
        }
        catch (EditorException)
        {
        }
        Load();
    }

    // --- меню -----------------------------------------------------------------------------------------

    /// <summary>Правая кнопка: пункты даёт редактор — для файла или папки под мышью, а на пустом месте — для открытой папки.</summary>
    private void ShowMenu(string? path, Vector2 at)
    {
        List<MenuItem> items;
        try
        {
            items = MenuItem.Read(Call("project_menu", new() { ["path"] = path }));
        }
        catch (EditorException)
        {
            return;
        }
        menu?.Close();
        menu = Built(items, path);
        menu.Show(rootVisualElement, at);
    }

    private PopupMenu Built(IReadOnlyList<MenuItem> items, string? path)
    {
        var built = new PopupMenu();
        foreach (var item in items)
        {
            if (item.Title.Length == 0) built.AddSeparator();
            else if (item.Items.Count > 0) built.AddSubmenu(item.Title, Built(item.Items, path));
            else built.Add(item.Title, () => Do("project_do", new() { ["do"] = item.Do, ["arg"] = item.Arg, ["path"] = path }), item.Enabled);
        }
        return built;
    }

    // --- перетаскивание -------------------------------------------------------------------------------

    /// <summary>Куда упадёт то, что тянут внутри окна: папка в дереве, плитка папки или открытая папка; мимо всего — null.</summary>
    private string? Target(Vector2 at) => tree.FolderAt(at) ?? (grid.FolderAt(at) is { } folder ? folder.Length > 0 ? folder : state.Folder : null);

    /// <summary>Файлы тянут. Над папкой — обвести её; унесли за край окна — дальше их несёт редактор (в сцену, в «Свойства»).</summary>
    private void Carry(IReadOnlyList<string> paths, Vector2 at)
    {
        if (carried) return;
        var all = rootVisualElement.layout;
        ShowGhost(paths, at);
        if (!all.Contains(at))
        {
            carried = true;
            Mark(null);
            ghost.style.display = DisplayStyle.None;        // дальше картинку у курсора показывает редактор
            Do("project_carry", new() { ["paths"] = paths.ToArray() });
            return;
        }
        Mark(Target(at) is { } target && Fits(paths, target) ? target : null);
    }

    /// <summary>Картинка первого из тех, кого несут, чуть правее и ниже курсора; несут несколько — рядом их число.</summary>
    private void ShowGhost(IReadOnlyList<string> paths, Vector2 at)
    {
        var first = grid.Files.FirstOrDefault(f => f.Path == paths[0]);
        if (first is null) return;
        ghostPicture.source = first.Icon;
        ghostCount.text = paths.Count > 1 ? paths.Count.ToString() : "";
        ghost.style.display = DisplayStyle.Flex;
        ghost.style.left = at.X + 10;
        ghost.style.top = at.Y + 10;
    }

    /// <summary>Видна ли сейчас картинка у курсора (для тестов).</summary>
    public bool GhostShown => ghost.style.display != DisplayStyle.None;

    /// <summary>Отпустили. Над папкой — переложить туда (ссылки на файлы редактор исправит сам).</summary>
    private void Put(IReadOnlyList<string> paths, Vector2 at)
    {
        Mark(null);
        ghost.style.display = DisplayStyle.None;
        if (carried)
        {
            carried = false;                // это редактор сказал «кнопку отпустили» после своего перетаскивания
            return;
        }
        if (Target(at) is { } target && Fits(paths, target))
            Do("project_move", new() { ["paths"] = paths.ToArray(), ["folder"] = target });
    }

    /// <summary>Можно ли переложить в эту папку: не туда, где уже лежит, не в себя и не в свою же папку внутри.</summary>
    private static bool Fits(IReadOnlyList<string> paths, string folder) =>
        paths.All(path => Parent(path) != folder && path != folder && !folder.StartsWith(path + "/", StringComparison.Ordinal));

    private void Mark(string? folder)
    {
        tree.Mark(folder);
        grid.Mark(folder);
    }

    /// <summary>В окно бросили снаружи: файлы — принести в проект (в эту папку), объекты сцены — сделать префаб.</summary>
    private bool Brought(string folder, IReadOnlyList<string> entities, IReadOnlyList<string> files)
    {
        if (files.Count > 0) Do("project_drop", new() { ["files"] = files.ToArray(), ["folder"] = folder });
        else if (entities.Count > 0) Do("project_drop_entities", new() { ["ids"] = entities.ToArray() });
        return files.Count > 0 || entities.Count > 0;
    }
}
