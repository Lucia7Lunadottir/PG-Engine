using System.Numerics;
using System.Text.Json;
using PG.Editor.InputActions;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.UiCanvas;

/// <summary>
/// Окно холста на вкладке «Интерфейс»: сверху «Добавить» и кнопки выравнивания, под ними — поле (<see cref="CanvasField"/>).
/// Холста в сцене нет — вместо поля кнопка «Создать холст».
/// <para>
/// Окно ничего не хранит: холст спрашивает командой canvas_state, а правки просит командами canvas_put, canvas_align,
/// canvas_reorder, canvas_add… — редактор записывает их в документ, с Ctrl+Z. Элементы холста — обычные объекты сцены:
/// Delete, копирование и дублирование делает сам редактор по выделению.
/// </para>
/// </summary>
public sealed class CanvasWindow : EditorWindow
{
    /// <summary>К чему прижимают выделенное: сторона для canvas_align и значок кнопки.</summary>
    private static readonly (string Side, string Mark)[] Sides =
        [("left", "⇤"), ("center_x", "↔"), ("right", "⇥"), ("top", "⤒"), ("center_y", "↕"), ("bottom", "⤓")];

    private readonly CanvasField canvas = new();
    private readonly List<Button> aligns = [];
    private Button add = null!;
    private Button start = null!;
    private InterfaceBar top = null!;
    private PopupMenu? menu;
    private string shape = "";

    public CanvasField Field => canvas;

    /// <summary>«Создать холст»: видна, пока холста нет.</summary>
    public Button StartButton => start;

    public Button AddButton => add;

    /// <summary>Полоса «что открыто / ＋ / экран» над холстом.</summary>
    public InterfaceBar Top => top;

    /// <summary>Кнопки выравнивания по порядку <see cref="Sides"/>.</summary>
    public IReadOnlyList<Button> AlignButtons => aligns;

    public override void CreateGUI()
    {
        titleContent = "Canvas";
        EditorWords.Load(["ui.add", "ui.start", "menu.create", .. Sides.Select(s => $"ui.align_{s.Side}")]);
        var root = rootVisualElement;
        root.AddToClassList("cv-window");
        start = new Button(() => Do("canvas_add", new() { ["preset"] = "canvas" })) { text = EditorWords.Of("ui.start") };
        start.AddToClassList("cv-start");
        top = new InterfaceBar(ShowMenu);
        root.Add(top);
        root.Add(Bar());
        root.Add(start);
        root.Add(canvas);
        canvas.Selected += ids => Do("canvas_select", new() { ["ids"] = ids.ToArray() });
        canvas.Placed += (boxes, merge) => Do("canvas_put", new() { ["boxes"] = boxes.ToDictionary(b => b.Key, b => Numbers(b.Value)), ["merge"] = merge });
        canvas.Reordered += (id, at) => Do("canvas_reorder", new() { ["id"] = id, ["x"] = at.X, ["y"] = at.Y });
        canvas.PictureDropped += (path, at) => Do("canvas_drop", new() { ["path"] = path, ["x"] = at.X, ["y"] = at.Y });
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
        var gap = new VisualElement();
        gap.AddToClassList("cv-gap");
        bar.Add(add);
        bar.Add(gap);
        foreach (var (side, mark) in Sides)
        {
            var button = InputLook.Small(mark, () => Do("canvas_align", new() { ["side"] = side }), EditorWords.Of($"ui.align_{side}"));
            aligns.Add(button);
            bar.Add(button);
        }
        return bar;
    }

    /// <summary>Меню «Добавить»: элементы интерфейса, какие знает редактор.</summary>
    public PopupMenu AddMenu()
    {
        var built = new PopupMenu();
        foreach (var (key, title) in canvas.Scene.State.Presets) built.Add(title, () => Do("canvas_add", new() { ["preset"] = key }));
        return built;
    }

    private void ShowMenu(PopupMenu built, Vector2 at)
    {
        menu?.Close();
        menu = built;
        built.Show(rootVisualElement, at);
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

    /// <summary>Перечитать холст. Ответ тот же, что в прошлый раз, — ничего не трогаем.</summary>
    private void Load()
    {
        top.Load();
        JsonElement answer;
        try
        {
            answer = ExtensionHost.Current.Bridge.Call("canvas_state", []);
        }
        catch (EditorException)
        {
            return;
        }
        string now = answer.GetRawText();
        if (now == shape) return;
        shape = now;
        var state = CanvasState.Read(answer);
        canvas.Show(state);
        bool open = state.Canvas.Length > 0;
        start.style.display = open ? DisplayStyle.None : DisplayStyle.Flex;
        foreach (var button in aligns) button.SetEnabled(state.Movable.Count > 0);
    }
}
