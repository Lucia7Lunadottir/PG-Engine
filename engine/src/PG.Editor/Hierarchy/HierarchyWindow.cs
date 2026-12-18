using System.Numerics;
using System.Text.Json;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.Hierarchy;

/// <summary>
/// Окно «Иерархия» на C#: поиск, кнопка «Новая папка» и список объектов сцены (<see cref="HierarchyList"/>).
/// Что в сцене — спрашивает у редактора одной командой (hierarchy); всё, что делает человек (выделил, переименовал,
/// перетащил, выбрал в меню), уходит редактору командами hierarchy_… — так правки идут через документ и отменяются Ctrl+Z.
/// </summary>
public sealed class HierarchyWindow : EditorWindow
{
    private readonly HierarchyTree tree = new();
    private readonly HierarchyList list;
    private readonly TextField search = new();
    private PopupMenu? menu;
    private string shape = "";
    private PrefabHeader prefab = null!;

    /// <summary>«‹ Имя префаба» над списком — в режиме префаба.</summary>
    public PrefabHeader Prefab => prefab;

    public HierarchyWindow()
    {
        list = new HierarchyList(tree);
    }

    public HierarchyList List => list;

    public HierarchyTree Tree => tree;

    /// <summary>«＋» над списком: открывает меню «Создать».</summary>
    public Button AddButton { get; private set; } = null!;

    /// <summary>Меню, которое сейчас показано (или показывалось последним).</summary>
    public PopupMenu? Menu => menu;

    private static JsonElement Call(string name, Dictionary<string, object?>? with = null) => ExtensionHost.Current.Bridge.Call(name, with);

    public override void CreateGUI()
    {
        titleContent = "Hierarchy";
        EditorWords.Load(["hierarchy.search", "hierarchy.skeleton", "folder.new", "menu.create", "prefab.create", "edit.rename", "prefab.stage_back", "prefab.stage_title"]);
        var root = rootVisualElement;
        root.AddToClassList("hr-window");
        var bar = new Row();
        bar.AddToClassList("hr-bar");
        search.placeholder = EditorWords.Of("hierarchy.search");
        search.AddToClassList("hr-search");
        search.RegisterValueChangedCallback(e =>
        {
            tree.Filter = e.newValue;
            list.Redraw();
        });
        AddButton = new Button { text = "＋", tooltip = EditorWords.Of("menu.create") };
        AddButton.AddToClassList("hr-add-button");
        AddButton.RegisterCallback<ClickEvent>(_ => ShowCreateMenu(new Vector2(AddButton.layout.x, AddButton.layout.yMax)));
        bar.Add(search);
        bar.Add(AddButton);
        prefab = new PrefabHeader(() => Call("prefab_close"));
        root.Add(prefab);
        root.Add(bar);
        root.Add(list);
        list.Selected += ids => Call("hierarchy_select", new() { ["ids"] = ids.ToArray() });
        list.BoneChosen += (entity, bone) => Call("hierarchy_select", new() { ["ids"] = new[] { entity }, ["bone"] = bone });
        list.FocusWanted += () => Call("hierarchy_focus");
        list.Renamed += (id, name) => Call("hierarchy_rename", new() { ["id"] = id, ["name"] = name });
        list.Dropped += (ids, target, place) =>
            Call("hierarchy_drop", new() { ["ids"] = ids.ToArray(), ["target"] = target, ["place"] = place.ToString().ToLowerInvariant() });
        list.DraggedOut += ids => Call("hierarchy_drag", new() { ["ids"] = ids.ToArray() });
        list.FilesDropped += (files, target, place) =>
            Call("hierarchy_place_files", new() { ["files"] = files.ToArray(), ["target"] = target, ["place"] = place.ToString().ToLowerInvariant() });
        list.MenuWanted += ShowMenu;
        Load(reveal: true);
    }

    public override void OnSelectionChange() => Load(reveal: true);

    public override void OnHierarchyChange() => Load(reveal: false);

    /// <summary>Спросить редактор, что в сцене, и показать. Строки перестраиваются, только если поменялось то, что в них видно.</summary>
    private void Load(bool reveal)
    {
        JsonElement answer;
        try
        {
            answer = Call("hierarchy");
        }
        catch (EditorException)
        {
            return;
        }
        prefab.Show(answer.TryGetProperty("prefab", out var open) ? open.GetString() ?? "" : "");
        string now = answer.GetProperty("rows").GetRawText() + (answer.TryGetProperty("bones", out var bones) ? bones.GetRawText() : "");
        if (now != shape)
        {
            shape = now;
            tree.Show(HierarchyTree.Read(answer, EditorWords.Of("hierarchy.skeleton")));
        }
        string[] chosen = [.. answer.GetProperty("selection").EnumerateArray().Select(e => e.GetString()!)];
        string bone = bones.ValueKind == JsonValueKind.Object && bones.TryGetProperty("chosen", out var b) ? b.GetString() ?? "" : "";
        if (bone.Length > 0 && chosen.Length > 0) chosen = [.. chosen, HierarchyTree.BoneKey(chosen[^1], bone)];     // выбранная кость — тоже выделенной строкой
        string pointed = answer.TryGetProperty("pointed", out var p) ? p.GetString() ?? "" : "";
        if (pointed.Length > 0) list.Point(pointed);
        else if (list.Renaming.Length == 0) list.Point("");
        if (list.Renaming.Length == 0) list.ShowSelection(chosen, reveal);
    }

    private static void Run(string command) => Call("hierarchy_run", new() { ["key"] = command });

    /// <summary>Что редактор предлагает в меню для объекта id (пусто — для сцены); null — редактор не ответил.</summary>
    private static JsonElement? MenuOf(string id)
    {
        try
        {
            return Call("hierarchy_menu", new() { ["id"] = id });
        }
        catch (EditorException)
        {
            return null;
        }
    }

    /// <summary>Меню «Создать»: группы (3D, свет, интерфейс…), в каждой — что создать. parent — внутрь какого объекта; пусто — в сцену.</summary>
    private static PopupMenu CreateMenu(JsonElement about, string parent)
    {
        var create = new PopupMenu();
        foreach (var group in about.GetProperty("create").EnumerateArray())
        {
            var inside = new PopupMenu();
            foreach (var preset in group.GetProperty("items").EnumerateArray())
            {
                string name = preset.GetProperty("preset").GetString()!;
                inside.Add(preset.GetProperty("title").GetString()!, () => Call("create", new() { ["preset"] = name, ["parent"] = parent.Length > 0 ? parent : null }));
            }
            create.AddSubmenu(group.GetProperty("title").GetString()!, inside);
        }
        return create;
    }

    private void Show(PopupMenu built, Vector2 at)
    {
        menu?.Close();
        menu = built;
        built.Show(rootVisualElement, at);
    }

    /// <summary>Кнопка «＋»: то же меню «Создать», что по правой кнопке, — объект встаёт в сцену; внизу — «Новая папка».</summary>
    private void ShowCreateMenu(Vector2 at)
    {
        if (MenuOf("") is not { } about) return;
        var built = CreateMenu(about, "");
        built.AddSeparator();
        built.Add(EditorWords.Of("folder.new"), () => Run("folder.new"));
        Show(built, at);
    }

    /// <summary>Правая кнопка: «Создать» (внутрь объекта под мышью), префаб, переименовать и команды редактора.</summary>
    private void ShowMenu(string id, Vector2 at)
    {
        if (MenuOf(id) is not { } about) return;
        var built = new PopupMenu();
        built.AddSubmenu(EditorWords.Of("menu.create"), CreateMenu(about, id));
        if (id.Length > 0)
        {
            built.Add(EditorWords.Of("prefab.create"), () => Call("hierarchy_prefab"));
            built.Add(EditorWords.Of("edit.rename"), () => list.Rename(id));
        }
        built.AddSeparator();
        foreach (var command in about.GetProperty("commands").EnumerateArray())
        {
            string key = command.GetProperty("key").GetString()!;
            built.Add(command.GetProperty("title").GetString()!, () => Run(key));
        }
        Show(built, at);
    }
}
