using System.Numerics;
using System.Text.Json;
using PG.Editor.Hierarchy;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.PageDesigner;

/// <summary>
/// Дизайнер страницы HTML на вкладке «Интерфейс»: сверху «Добавить», слева список элементов (то же дерево, что в «Иерархии»:
/// перетащить — вложить или переставить), справа сама страница (<see cref="PageField"/>).
/// <para>
/// Окно ничего не хранит: страницу спрашивает командой page_state, а правки просит командами page_pick, page_put,
/// page_resize, page_move, page_add, page_remove… — редактор меняет текст HTML через документ, с Ctrl+Z.
/// Стили и атрибуты выделенного элемента правят «Свойства».
/// </para>
/// </summary>
public sealed class PageWindow : EditorWindow
{
    private readonly HierarchyTree tree = new();
    private readonly PageField page = new();
    private readonly NameAsk asked = new();
    private HierarchyList list = null!;
    private Button add = null!;
    private UiCanvas.InterfaceBar top = null!;
    private PopupMenu? menu;
    private string shape = "";

    public PageField Field => page;

    /// <summary>Список элементов страницы.</summary>
    public HierarchyList List => list;

    public Button AddButton => add;

    /// <summary>Полоса «что открыто / ＋ / экран» над страницей.</summary>
    public UiCanvas.InterfaceBar Top => top;

    /// <summary>Вопрос «какая надпись» после двойного щелчка по элементу.</summary>
    public NameAsk Asked => asked;

    public override void CreateGUI()
    {
        titleContent = "Page";
        EditorWords.Load(["ui.add", "ui.wrap", "edit.duplicate", "edit.delete", "page.text", "menu.create"]);
        var root = rootVisualElement;
        root.AddToClassList("pd-window");
        list = new HierarchyList(tree);
        list.AddToClassList("pd-tree");
        var body = new VisualElement();
        body.AddToClassList("pd-body");
        body.Add(list);
        body.Add(page);
        top = new UiCanvas.InterfaceBar(ShowMenu);
        root.Add(top);
        root.Add(Bar());
        root.Add(body);
        list.Selected += ids => Do("page_pick", new() { ["index"] = ids.Count > 0 ? PageState.Index(ids[^1]) : -1 });
        list.Dropped += (ids, target, place) => Move(ids, target, place);
        list.MenuWanted += (id, at) => ShowMenu(ElementMenu(id), at);
        list.RegisterCallback<KeyDownEvent>(e =>
        {
            if (e.key == "Delete" && page.Scene.State.Chosen is not null) Do("page_remove", []);
        });
        page.Picked += index => Do("page_pick", new() { ["index"] = index });
        page.Put += (box, merge) => Do("page_put", new() { ["box"] = Numbers(box), ["merge"] = merge });
        page.Resized += (box, handle) => Do("page_resize", new() { ["box"] = Numbers(box), ["x"] = handle.X, ["y"] = handle.Y });
        page.MovedTo += (target, where) => Do("page_move", new() { ["index"] = page.Scene.State.Selected, ["target"] = target, ["where"] = where });
        page.RemoveWanted += () => Do("page_remove", []);
        page.DuplicateWanted += () => Do("page_duplicate", []);
        page.TextWanted += AskText;
        Load();
    }

    public override void OnHierarchyChange() => Load();

    public override void OnSelectionChange() => Load();

    private VisualElement Bar()
    {
        var bar = new Row();
        bar.AddToClassList("cv-bar");
        add = new Button { text = EditorWords.Of("ui.add") };
        add.RegisterCallback<ClickEvent>(_ => ShowMenu(AddMenu(), new Vector2(add.layout.x, add.layout.yMax)));
        asked.AddToClassList("pd-ask");
        bar.Add(add);
        bar.Add(asked);
        return bar;
    }

    /// <summary>Меню «Добавить»: пустышка, ряд, столбик, текст, кнопка… — что знает редактор.</summary>
    public PopupMenu AddMenu()
    {
        var built = new PopupMenu();
        foreach (var (kind, title) in page.Scene.State.Snippets) built.Add(title, () => Do("page_add", new() { ["kind"] = kind }));
        return built;
    }

    /// <summary>Меню элемента в списке: вложить в пустышку, дублировать, удалить. Сначала он выделяется.</summary>
    public PopupMenu ElementMenu(string id)
    {
        var built = new PopupMenu();
        if (PageState.Index(id) <= 0) return built;
        Do("page_pick", new() { ["index"] = PageState.Index(id) });
        built.Add(EditorWords.Of("ui.wrap"), () => Do("page_wrap", []));
        built.Add(EditorWords.Of("edit.duplicate"), () => Do("page_duplicate", []));
        built.Add(EditorWords.Of("edit.delete"), () => Do("page_remove", []));
        return built;
    }

    private void ShowMenu(PopupMenu built, Vector2 at)
    {
        if (built.Texts.Count == 0) return;
        menu?.Close();
        menu = built;
        built.Show(rootVisualElement, at);
    }

    /// <summary>В списке перетащили строку: в другой элемент, выше или ниже него; мимо строк — в саму страницу.</summary>
    private void Move(IReadOnlyList<string> ids, string target, DropPlace place)
    {
        if (ids.Count == 0) return;
        int onto = target.Length > 0 ? PageState.Index(target) : 0;
        string where = onto == 0 ? "into" : place.ToString().ToLowerInvariant();
        Do("page_move", new() { ["index"] = PageState.Index(ids[0]), ["target"] = onto, ["where"] = where });
    }

    /// <summary>Двойной щелчок: спросить новую надпись в поле над страницей.</summary>
    private void AskText()
    {
        var state = page.Scene.State;
        if (!state.Writes) return;
        asked.Ask(EditorWords.Of("page.text"), state.Text, text => Do("page_set", new() { ["what"] = "text", ["name"] = "", ["value"] = text }));
    }

    private static float[] Numbers(Rect box) => [box.x, box.y, box.width, box.height];

    // --- разговор с редактором ----------------------------------------------------------------------

    /// <summary>Попросить редактор и показать, что получилось.</summary>
    private void Do(string name, Dictionary<string, object?> with)
    {
        try
        {
            ExtensionHost.Current.Bridge.Call(name, with);
        }
        catch (EditorException)
        {
        }
        Load();
    }

    /// <summary>Перечитать страницу. Ответ тот же, что в прошлый раз, — ничего не трогаем.</summary>
    private void Load()
    {
        top.Load();
        JsonElement answer;
        try
        {
            answer = ExtensionHost.Current.Bridge.Call("page_state", []);
        }
        catch (EditorException)
        {
            return;
        }
        string now = answer.GetRawText();
        if (now == shape) return;
        shape = now;
        var state = PageState.Read(answer);
        page.Show(state);
        tree.Show(state.Rows);
        list.ShowSelection(state.Selected > 0 ? [PageState.Key(state.Selected)] : [], reveal: true);
        add.SetEnabled(state.File.Length > 0);
    }
}
