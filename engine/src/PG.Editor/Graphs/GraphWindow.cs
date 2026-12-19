using System.Numerics;
using System.Text.Json;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.Graphs;

/// <summary>
/// Окно графа на C#: полоска сверху (кнопка «Добавить», имя файла, подсказка, галочка «Превью») и поле с узлами.
/// Одно и то же для Shader Graph, VFX Graph и «Логики»: какие бывают узлы и какие у них кружки, знает редактор.
/// <para>
/// Окно ничего не хранит: спрашивает поле командой graph_state, отметки отладчика — graph_marks, а правки просит
/// командами graph_add, graph_move, graph_connect… — редактор записывает их в документ, с Ctrl+Z.
/// Delete, копирование и дублирование узлов делает сам редактор — по выделению, как у объектов сцены.
/// </para>
/// <para>
/// У любого графа есть два места для своего: полоса над полем (<see cref="Header"/>) и панель справа
/// (<see cref="Blackboard"/>). «Логика» ставит туда «Собрать», переменные, интерфейсы и типы.
/// </para>
/// </summary>
public abstract class GraphWindow : EditorWindow
{
    /// <summary>Насколько вспышка «узел сработал» гаснет за такт окна: целиком — примерно за полсекунды.</summary>
    private const float Fade = .08f;

    private readonly GraphField graph = new();
    private readonly NodeSearch search = new();
    private readonly Label title = new();
    private readonly GraphPath path = new();
    private readonly GraphLayerTabs layers = new();
    private Toggle previews = null!;
    private string marksShape = "";
    private long flashes;
    private long centres;

    /// <summary>Чей граф: shader, vfx или logic.</summary>
    protected abstract string Section { get; }

    public GraphField Field => graph;

    public NodeSearch Search => search;

    public override void CreateGUI()
    {
        titleContent = "Graph";
        EditorWords.Load(["graph.add", "graph.hint", "graph.previews", "graph.settings_tip", "hierarchy.search"]);
        var root = rootVisualElement;
        root.AddToClassList("gr-window");
        if (Header() is { } header) root.Add(header);
        root.Add(Bar());
        root.Add(Body());
        root.Add(search);
        graph.Selected += (ids, touch) => Tell("graph_select", new() { ["ids"] = ids.ToArray(), ["touch"] = touch });
        graph.Moved += places => Do("graph_move", new() { ["places"] = places.ToDictionary(p => p.Key, p => new[] { p.Value.X, p.Value.Y }) });
        graph.Connected += (source, output, target, input) =>
            Do("graph_connect", new() { ["source"] = source, ["output"] = output, ["target"] = target, ["input"] = input });
        graph.Resized += (frame, size) => Do("graph_resize", new() { ["id"] = frame, ["width"] = size.X, ["height"] = size.Y });
        graph.FrameWanted += ids => Do("graph_frame", new() { ["ids"] = ids.ToArray() });
        graph.BreakWanted += ids => Tell("graph_break", new() { ["ids"] = ids.ToArray() });
        graph.GroupWanted += ids => Do("graph_group", new() { ["ids"] = ids.ToArray() });
        graph.EnterWanted += group => Do("graph_enter", new() { ["group"] = group });
        graph.ViewMoved += middle => Tell("graph_view", new() { ["x"] = middle.X, ["y"] = middle.Y });
        graph.SearchWanted += (at, put, from) => OpenSearch(new Vector2(graph.layout.x, graph.layout.y) + at, put, from);
        Reload();
    }

    public override void OnHierarchyChange() => Reload();

    public override void OnSelectionChange() => Reload();

    // --- места для своего у графа -------------------------------------------------------------------

    /// <summary>Полоса над полем графа: свои кнопки и подсказки. null — её нет.</summary>
    protected virtual VisualElement? Header() => null;

    /// <summary>Панель справа от поля: переменные, свойства графа. null — поле во всю ширину.</summary>
    protected virtual VisualElement? Blackboard() => null;

    /// <summary>Перечитать то, что показано в <see cref="Header"/> и <see cref="Blackboard"/>.</summary>
    protected virtual void LoadAround()
    {
    }

    /// <summary>Перечитать всё окно: поле и то, что вокруг него.</summary>
    protected void Reload()
    {
        Load();
        LoadAround();
    }

    /// <summary>Поле графа, а если у графа есть панель справа — строка из поля и панели.</summary>
    private VisualElement Body()
    {
        var board = Blackboard();
        if (board is null) return graph;
        var body = new VisualElement();
        body.AddToClassList("gr-body");
        var place = new VisualElement();            // панель высокая: её место держит ширину, а сама она прокручивается внутри него
        place.AddToClassList("gr-board");
        board.AddToClassList("gr-board-inside");
        place.Add(board);
        body.Add(graph);
        body.Add(place);
        return body;
    }

    private VisualElement Bar()
    {
        var bar = new VisualElement();
        bar.AddToClassList("gr-bar");
        var add = new Button(() => OpenSearch(new Vector2(12, graph.layout.y), Middle(), null)) { text = EditorWords.Of("graph.add") };
        add.AddToClassList("gr-add");
        title.AddToClassList("gr-file");
        path.Entered += group => Do("graph_enter", new() { ["group"] = group });
        layers.Opened += layer => Do("graph_layer", new() { ["do"] = "open", ["id"] = layer });
        layers.Added += () => Do("graph_layer", new() { ["do"] = "add" });
        title.RegisterCallback<PointerDownEvent>(_ => Tell("graph_layer", new() { ["do"] = "settings" }));     // поля графа — в «Свойства»
        var hint = new Label(EditorWords.Of("graph.hint"));
        hint.AddToClassList("gr-hint");
        previews = new Toggle(EditorWords.Of("graph.previews"));
        previews.AddToClassList("gr-previews");
        previews.RegisterValueChangedCallback(e => Do("graph_previews", new() { ["on"] = e.newValue }));
        bar.Add(add);
        bar.Add(title);
        bar.Add(layers);
        bar.Add(path);
        bar.Add(hint);
        bar.Add(previews);
        return bar;
    }

    /// <summary>Точка поля посередине окна: туда встаёт узел из кнопки «Добавить».</summary>
    private Vector2 Middle() => graph.Layout.ToField(new Vector2(graph.layout.width, graph.layout.height) / 2);

    // --- разговор с редактором ----------------------------------------------------------------------

    private JsonElement Call(string name, Dictionary<string, object?> with)
    {
        with["section"] = Section;
        return ExtensionHost.Current.Bridge.Call(name, with);
    }

    /// <summary>Сказать редактору без перечитывания поля (выделение, вид): он сам сообщит, если что-то поменялось.</summary>
    private void Tell(string name, Dictionary<string, object?> with)
    {
        try
        {
            Call(name, with);
        }
        catch (EditorException)
        {
        }
    }

    /// <summary>Попросить правку и показать, что получилось.</summary>
    private void Do(string name, Dictionary<string, object?> with)
    {
        Tell(name, with);
        Load();
    }

    /// <summary>Перечитать: сначала отметки (это дёшево), а поле — только если оно поменялось.</summary>
    private void Load()
    {
        JsonElement answer;
        try
        {
            answer = Call("graph_marks", []);
        }
        catch (EditorException)
        {
            return;
        }
        var marks = GraphMarks.Read(answer);
        bool fresh = marks.Version != graph.Scene.State.Version;
        string shape = answer.GetRawText();
        if (!fresh && shape == marksShape) return;
        marksShape = shape;
        graph.Scene.Marks = marks;
        if (fresh) ShowState();
        else graph.Painter.Paint(graph.Scene);
        Flash(marks);
        if (marks.Centres != centres)
        {
            centres = marks.Centres;
            graph.CentreOn(marks.Centre);
        }
    }

    private void ShowState()
    {
        GraphState state;
        try
        {
            state = GraphState.Read(Call("graph_state", []));
        }
        catch (EditorException)
        {
            return;
        }
        title.text = state.Title;
        path.Show(state.Path);
        layers.Show(state.Layers, state.Layer);
        title.tooltip = state.Settings ? EditorWords.Of("graph.settings_tip") : "";
        previews.style.display = state.Previews is null ? DisplayStyle.None : DisplayStyle.Flex;
        previews.SetValueWithoutNotify(state.Previews == true);
        graph.Show(state);
    }

    // --- вспышки «узел сработал в игре» -------------------------------------------------------------

    private void Flash(GraphMarks marks)
    {
        foreach (string id in marks.Active)             // текущее состояние «Поведения» горит, пока оно текущее
        {
            graph.Scene.Glow[id] = 1;
            graph.Painter.Redraw(id, graph.Scene);
        }
        if (graph.Scene.Glow.Count > 0) KeepUpdating(true);       // и прежнее текущее, и игра кончилась — догорит само
        if (marks.Flashes == flashes) return;
        flashes = marks.Flashes;
        foreach (string id in marks.Flashed)
        {
            graph.Scene.Glow[id] = 1;
            graph.Painter.Redraw(id, graph.Scene);
        }
        KeepUpdating(true);
    }

    public override void Update()
    {
        search.Tick();
        var glow = graph.Scene.Glow;
        if (glow.Count == 0) return;
        var active = graph.Scene.Marks.Active;
        foreach (string id in glow.Keys.ToArray())
        {
            if (active.Contains(id)) continue;          // горит, пока игра говорит, что оно текущее
            glow[id] -= Fade;
            if (glow[id] <= 0) glow.Remove(id);
            graph.Painter.Redraw(id, graph.Scene);
        }
        if (glow.Count == 0 || glow.Keys.All(active.Contains)) KeepUpdating(false);
    }

    // --- поиск узлов --------------------------------------------------------------------------------

    /// <summary>Открыть поиск у точки окна; выбранный узел встанет в точку поля put. from — провод, отпущенный в пустоте.</summary>
    private void OpenSearch(Vector2 at, Vector2 put, WireEnd? from)
    {
        var with = new Dictionary<string, object?>();
        if (from is not null) (with["kind"], with["is_input"]) = (from.Kind, from.IsInput);
        JsonElement groups;
        try
        {
            groups = Call("graph_node_list", with);
        }
        catch (EditorException)
        {
            return;
        }
        var size = new Vector2(rootVisualElement.layout.width, rootVisualElement.layout.height);
        search.Open(at, size, groups, name => Put(name, put, from));
    }

    private void Put(string kind, Vector2 at, WireEnd? from)
    {
        var with = new Dictionary<string, object?> { ["kind"] = kind, ["x"] = at.X, ["y"] = at.Y };
        if (from is not null) (with["node"], with["port"], with["is_input"]) = (from.Node, from.Port, from.IsInput);
        Do("graph_add", with);
    }
}

/// <summary>Вкладка «Shader Graph».</summary>
public sealed class ShaderGraphWindow : GraphWindow
{
    protected override string Section => "shader";
}

/// <summary>Вкладка «VFX Graph».</summary>
public sealed class VfxGraphWindow : GraphWindow
{
    protected override string Section => "vfx";
}

/// <summary>Вкладка «Граф»: графы своих видов ([GraphKind] в коде игры или движка) — диалоги, квесты, свои.</summary>
public sealed class KindGraphWindow : GraphWindow
{
    protected override string Section => "graph";
}
