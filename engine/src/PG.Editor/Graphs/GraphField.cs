using System.Numerics;
using PG.UIElements;

namespace PG.Editor.Graphs;

/// <summary>Конец провода, отпущенного над пустым местом: от какого кружка тянули (поиск покажет только подходящие узлы).</summary>
public sealed record WireEnd(string Node, string Port, string Kind, bool IsInput);

/// <summary>
/// Поле графа — элемент PG UI: показывает узлы и провода и слушает мышь. Сам граф не правит: говорит событиями, что сделали
/// (выделили, перетащили, соединили, попросили поиск узлов), а записывает окно (<see cref="GraphWindow"/>) через редактор.
/// <para>
/// Левая кнопка: по кружку — тянуть провод, по узлу — выделить и тащить, по углу рамки — растянуть, по пустому — рамка
/// выделения (с Ctrl — добавить). Средняя кнопка — двигать вид, колесо — масштаб. Правая кнопка и пробел — поиск узлов.
/// C — рамка-комментарий вокруг выделенного, F9 — точка остановки.
/// </para>
/// </summary>
public sealed class GraphField : NodeField
{
    private string tipOf = "";
    private (string Id, DateTime When) clicked = ("", DateTime.MinValue);

    /// <summary>Сколько ждать второго щелчка, чтобы он был двойным.</summary>
    private static readonly TimeSpan DoubleClick = TimeSpan.FromMilliseconds(400);

    public GraphField()
    {
        Painter = new GraphPainter(Layout, this);
        RegisterCallback<ContextClickEvent>(e => AskSearch(e.localPosition, null));
        RegisterCallback<KeyDownEvent>(e => Key(e.key));
        RegisterCallback<GeometryChangedEvent>(_ => Sized());
    }

    public GraphScene Scene { get; } = new();
    public GraphPainter Painter { get; }
    public override NodeSheet Sheet => Painter.Sheet;

    /// <summary>Выделили узлы и провода; touch — щелчком по узлу (показать его в «Свойствах»).</summary>
    public event Action<IReadOnlyCollection<string>, bool>? Selected;

    /// <summary>Узлы перетащили: новые места на поле.</summary>
    public event Action<IReadOnlyDictionary<string, Vector2>>? Moved;

    /// <summary>Провод довели до кружка: узел и выход, узел и вход.</summary>
    public event Action<string, string, string, string>? Connected;

    /// <summary>Рамку растянули.</summary>
    public event Action<string, Vector2>? Resized;

    /// <summary>Просят поиск узлов: где показать (точка окна), куда ставить узел (точка поля) и от какого кружка тянули провод.</summary>
    public event Action<Vector2, Vector2, WireEnd?>? SearchWanted;

    /// <summary>C: рамку-комментарий вокруг этих узлов.</summary>
    public event Action<IReadOnlyCollection<string>>? FrameWanted;

    /// <summary>F9: точку остановки на этих узлах.</summary>
    public event Action<IReadOnlyCollection<string>>? BreakWanted;

    /// <summary>G на выделенных узлах: собрать их в группу (вложенный граф).</summary>
    public event Action<IReadOnlyCollection<string>>? GroupWanted;

    /// <summary>Двойной щелчок по группе узлов: открыть её.</summary>
    public event Action<string>? EnterWanted;

    /// <summary>Вид подвинули: какая точка поля теперь посередине окна.</summary>
    public event Action<Vector2>? ViewMoved;

    /// <summary>Показать поле, как его прислал редактор.</summary>
    public void Show(GraphState state)
    {
        Forget();
        Painter.Pull(null);
        Sheet.Band(null);
        Scene.Show(state);
        Painter.Paint(Scene);
    }

    private string wanted = "";

    /// <summary>Окно получило размер: теперь можно показать посередине узел, о котором просили раньше.</summary>
    private void Sized()
    {
        if (wanted.Length > 0) CentreOn(wanted);
        else TellView();
    }

    /// <summary>Показать узел посередине окна. Размера окна ещё нет — как только появится.</summary>
    public void CentreOn(string id)
    {
        wanted = layout.width > 1 ? "" : id;
        if (wanted.Length > 0 || Scene.State.Node(id) is not { } node) return;
        var box = Scene.Box(node);
        Layout.CentreOn(new Vector2(box.x + box.width / 2, box.y + box.height / 2), new Vector2(layout.width, layout.height));
        Sheet.View();
        TellView();
    }

    private IReadOnlyCollection<string> ChosenNodes => [.. Scene.State.Nodes.Where(n => Scene.Selection.Contains(n.Id)).Select(n => n.Id)];

    // --- что жесты говорят окну ---------------------------------------------------------------------

    public void Select(HashSet<string> ids, bool touch)
    {
        bool same = ids.SetEquals(Scene.Selection);
        if (!same)
        {
            Scene.Selection.Clear();
            Scene.Selection.UnionWith(ids);
            Painter.Paint(Scene);
        }
        if (!same || touch) Selected?.Invoke(ids, touch);
    }

    public void TellMoved(IReadOnlyDictionary<string, Vector2> places) => Moved?.Invoke(places);

    public void TellConnected(string source, string output, string target, string input) => Connected?.Invoke(source, output, target, input);

    public void TellResized(string frame, Vector2 size) => Resized?.Invoke(frame, size);

    public void TellView() => ViewMoved?.Invoke(Layout.ToField(new Vector2(layout.width, layout.height) / 2));

    public void AskSearch(Vector2 at, WireEnd? from) => SearchWanted?.Invoke(at, Layout.ToField(at), from);

    // --- мышь и клавиши -----------------------------------------------------------------------------

    // --- общее поле узлов ----------------------------------------------------------------------------

    public override IReadOnlyCollection<string> Chosen => Scene.Selection;

    public override Dictionary<string, Vector2> Dragged => Scene.Moved;

    /// <summary>Едут выделенные узлы, а с рамкой — и те, что целиком в ней.</summary>
    public override Dictionary<string, Vector2> DragStart()
    {
        var start = new Dictionary<string, Vector2>();
        foreach (var node in Scene.State.Nodes.Where(node => Scene.Selection.Contains(node.Id)))
        {
            start[node.Id] = Scene.Place(node);
            if (!node.IsFrame) continue;
            foreach (var inside in Scene.Inside(node))
                start.TryAdd(inside.Id, Scene.Place(inside));
        }
        return start;
    }

    public override void ShowDragged(IReadOnlyCollection<string> ids) => Painter.Moved(ids, Scene);

    /// <summary>Отпустили: редактор записывает новые места одной отменой.</summary>
    public override void Dropped(IReadOnlyDictionary<string, Vector2> start)
    {
        var places = start.Keys
            .Where(id => Scene.Moved.TryGetValue(id, out var now) && now != start[id])
            .ToDictionary(id => id, id => Scene.Moved[id]);
        if (places.Count > 0) TellMoved(places);
    }

    public override IEnumerable<string> Touched(Rect band) => Scene.Touched(band);

    public override void ChooseBand(HashSet<string> ids) => Select(ids, false);

    protected override void ViewChanged() => TellView();

    /// <summary>Левая кнопка: по кружку — провод, по узлу — выделить и тащить, по проводу — выделить, по пустому — рамка.</summary>
    protected override void Press(PointerDownEvent e)
    {
        var onField = Layout.ToField(e.localPosition);
        if (Scene.PortAt(onField) is { } port)
        {
            Begin(new PullWire(this, port.Node, port.Spot));
            return;
        }
        if (Scene.NodeAt(onField) is { } node) Press(node, onField, e.ctrlKey);
        else if (Scene.WireAt(onField) is { } wire) Select(Picked(wire.Id, e.ctrlKey), true);       // провод с полями — в «Свойства»
        else Band(e.localPosition, e.ctrlKey);
    }

    /// <summary>
    /// Нажали на узел: выделить (с Ctrl — добавить или убрать) и тащить; за угол рамки — растягивать её;
    /// второй щелчок подряд по группе — открыть её.
    /// </summary>
    private void Press(GraphNode node, Vector2 onField, bool ctrl)
    {
        var now = DateTime.UtcNow;
        bool twice = clicked.Id == node.Id && now - clicked.When < DoubleClick;
        clicked = (node.Id, now);
        if (twice && node.Look == "group")
        {
            clicked = ("", now);
            EnterWanted?.Invoke(node.Id);
            return;
        }
        var box = Scene.Box(node);
        bool corner = node.IsFrame && onField.X > box.x + box.width - GraphLayout.Corner && onField.Y > box.y + box.height - GraphLayout.Corner;
        if (!Scene.Selection.Contains(node.Id) || ctrl) Select(Picked(node.Id, ctrl), true);
        else Selected?.Invoke(Scene.Selection, true);           // уже выделен: всё равно показать его в «Свойствах»
        if (!Scene.Selection.Contains(node.Id)) return;
        if (corner) Begin(new ResizeFrame(this, node));
        else DragChosen(Mouse);
    }

    private HashSet<string> Picked(string id, bool ctrl)
    {
        if (!ctrl) return [id];
        var chosen = new HashSet<string>(Scene.Selection);
        if (!chosen.Remove(id)) chosen.Add(id);
        return chosen;
    }

    protected override void Hover(Vector2 at) => Hint(Scene.NodeAt(Layout.ToField(at)));

    /// <summary>Подсказка под мышью: что делает узел, а если он не собрался — сначала ошибка.</summary>
    private void Hint(GraphNode? node)
    {
        string id = node?.Id ?? "";
        if (id == tipOf) return;
        tipOf = id;
        string tip = node?.Tip ?? "";
        tooltip = node is not null && Scene.Marks.Problems.TryGetValue(node.Id, out string? problem) ? $"⚠ {problem}\n\n{tip}" : tip;
    }

    private void Key(string key)
    {
        if (key == " ") AskSearch(Mouse, null);
        else if (key is "c" or "с" && Scene.State.Frames && ChosenNodes.Count > 0) FrameWanted?.Invoke(ChosenNodes);
        else if (key == "F9" && ChosenNodes.Count > 0) BreakWanted?.Invoke(ChosenNodes);
        else if (key is "g" or "п" && Scene.State.Groups && ChosenNodes.Count > 0) GroupWanted?.Invoke(ChosenNodes);
    }
}
