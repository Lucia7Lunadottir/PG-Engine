using System.Numerics;
using PG.Editor.Graphs;
using PG.UIElements;

namespace PG.Editor.Animators;

/// <summary>
/// Поле «Аниматора» — элемент PG UI: плашки состояний и стрелки между ними (как окно Animator в Unity). Сам контроллер
/// не правит: говорит событиями, что сделали, а записывает окно (<see cref="AnimatorWindow"/>) через редактор.
/// <para>
/// Левая кнопка: по плашке — выделить и тащить, по стрелке — выделить, по пустому — рамка (с Ctrl — добавить).
/// Двойной щелчок по группе — открыть её. Средняя кнопка — двигать вид, колесо — масштаб, правая — меню.
/// Delete — убрать выделенное, F — показать всё. Стрелку ведут из меню: следующий щелчок по плашке её заканчивает.
/// </para>
/// </summary>
public sealed class StateField : NodeField
{
    private static readonly TimeSpan DoubleClick = TimeSpan.FromMilliseconds(400);

    private string wire = "";               // от какой плашки сейчас ведут стрелку ("" — не ведут)
    private (string Id, DateTime When) clicked;
    private bool untouched;                 // вид ещё не двигали: окно меняет размер — поле снова показывается целиком

    public StateField()
    {
        Painter = new StatePainter(Layout, this);
        RegisterCallback<ContextClickEvent>(e => MenuWanted?.Invoke(e.position, Layout.ToField(e.localPosition), Scene.BoxAt(Layout.ToField(e.localPosition))));
        RegisterCallback<KeyDownEvent>(e => Key(e.key));
        RegisterCallback<GeometryChangedEvent>(_ => Sized());
    }

    public StateScene Scene { get; } = new();
    public StatePainter Painter { get; }
    public override NodeSheet Sheet => Painter.Sheet;

    /// <summary>От какой плашки сейчас ведут стрелку; "" — не ведут.</summary>
    public string Wire => wire;

    /// <summary>Выделение поменялось: окно скажет редактору, что показать справа.</summary>
    public event Action? Picked;

    /// <summary>Состояния и группы перетащили: новые места на поле.</summary>
    public event Action<IReadOnlyDictionary<string, Vector2>>? Moved;

    /// <summary>Стрелку довели до плашки: откуда, куда и где щёлкнули (точка окна — там покажут список «куда наружу»).</summary>
    public event Action<string, string, Vector2>? Connected;

    /// <summary>Просят открыть группу (двойной щелчок): её id или "up" — наружу.</summary>
    public event Action<string>? Entered;

    /// <summary>Правая кнопка: точка окна, точка поля и плашка под мышью (null — пустое место).</summary>
    public event Action<Vector2, Vector2, StateBox?>? MenuWanted;

    /// <summary>Delete: убрать выделенное.</summary>
    public event Action? RemoveWanted;

    /// <summary>Показать поле, как его прислал редактор. Другое поле (файл, слой, группа) — показать его целиком.</summary>
    public void Show(AnimatorState state)
    {
        bool other = state.View != Scene.State.View;
        Forget();
        Sheet.Band(null);
        Scene.Show(state);
        if (other) StopWire();
        if (other) Fit();
        if (other) untouched = true;
        Painter.Paint(Scene);
    }

    /// <summary>Игра рассказала, что играет: перерисовать полоски и стрелки (пока мышью ничего не тащат).</summary>
    public void ShowLive(AnimatorLive live)
    {
        Scene.Live = live;
        if (!Busy) Painter.Paint(Scene);
    }

    /// <summary>Окно получило другой размер: пока вид не двигали, поле показывается целиком (первый размер приходит не сразу).</summary>
    private void Sized()
    {
        if (untouched) Fit();
    }

    /// <summary>Показать все плашки. Размера окна ещё нет — покажутся, как только он появится (<see cref="Sized"/>).</summary>
    public void Fit()
    {
        if (layout.width <= 1 || Scene.Bounds() is not { } box) return;
        var roomy = new Rect(box.x - 60, box.y - 60, box.width + 120, box.height + 120);
        var first = Scene.State.Boxes.FirstOrDefault(b => b.First);
        var anchor = first is null ? new Vector2(box.x + box.width / 2, box.y + box.height / 2) : StateLayout.Middle(Scene.Place(first));
        Layout.Fit(roomy, new Vector2(layout.width, layout.height), StateLayout.MinZoom, 1, anchor);
        Sheet.View();
    }

    // --- что жесты и окно говорят полю ----------------------------------------------------------------

    public void Select(HashSet<string> boxes, HashSet<(string, string)> arrows)
    {
        if (boxes.SetEquals(Scene.Boxes) && arrows.SetEquals(Scene.Arrows)) return;
        Scene.Boxes.Clear();
        Scene.Boxes.UnionWith(boxes);
        Scene.Arrows.Clear();
        Scene.Arrows.UnionWith(arrows);
        Painter.Paint(Scene);
        Picked?.Invoke();
    }

    public void TellMoved(IReadOnlyDictionary<string, Vector2> places) => Moved?.Invoke(places);

    /// <summary>Начать вести стрелку от плашки: следующий щелчок по другой плашке её закончит.</summary>
    public void StartWire(string from) => wire = from;

    private void StopWire()
    {
        wire = "";
        Painter.Pull(null);
    }

    // --- общее поле узлов ------------------------------------------------------------------------------

    public override IReadOnlyCollection<string> Chosen => Scene.Boxes;

    public override Dictionary<string, Vector2> Dragged => Scene.Moved;

    public override Dictionary<string, Vector2> DragStart() =>
        Scene.State.Boxes.Where(box => Scene.Boxes.Contains(box.Id)).ToDictionary(box => box.Id, Scene.Place);

    public override void ShowDragged(IReadOnlyCollection<string> ids) => Painter.Moved(ids, Scene);

    /// <summary>
    /// Отпустили: редактор записывает новые места плашек одной отменой (Entry, Any State и Exit — тоже узлы графа);
    /// место «наружу» в файл не пишется — его помнит само поле.
    /// </summary>
    public override void Dropped(IReadOnlyDictionary<string, Vector2> start)
    {
        var places = new Dictionary<string, Vector2>();
        foreach (var (id, was) in start)
        {
            if (!Scene.Moved.TryGetValue(id, out var now) || now == was) continue;
            if (Scene.State.Box(id) is { Pinned: true }) Scene.Pin(id, now);
            else places[id] = now;
        }
        if (places.Count > 0) TellMoved(places);
    }

    public override IEnumerable<string> Touched(Rect band) => Scene.Touched(band);

    public override void ChooseBand(HashSet<string> ids) => Select(ids, []);

    /// <summary>Вид двигали сами: размер окна больше не показывает поле целиком заново.</summary>
    protected override void ViewChanged() => untouched = false;

    // --- мышь и клавиши -------------------------------------------------------------------------------

    /// <summary>Левая кнопка: ведут стрелку — закончить её; по плашке — выделить и тащить; по стрелке — выделить; по пустому — рамка.</summary>
    protected override void Press(PointerDownEvent e)
    {
        if (e.button != 0) return;
        var onField = Layout.ToField(e.localPosition);
        if (wire.Length > 0)
        {
            FinishWire(onField, e.position);
            return;
        }
        if (Scene.BoxAt(onField) is { } box) Press(box, e.ctrlKey);
        else if (Scene.ArrowAt(onField) is { } arrow) Select(e.ctrlKey ? [.. Scene.Boxes] : [], Toggled(Scene.Arrows, (arrow.From, arrow.To), e.ctrlKey));
        else Band(e.localPosition, e.ctrlKey);
    }

    private void FinishWire(Vector2 onField, Vector2 onWindow)
    {
        string from = wire;
        StopWire();
        if (Scene.BoxAt(onField) is { } end) Connected?.Invoke(from, end.Id, onWindow);
    }

    /// <summary>Нажали на плашку: выделить (с Ctrl — добавить или убрать) и тащить; второй щелчок подряд по группе — открыть её.</summary>
    private void Press(StateBox box, bool ctrl)
    {
        var now = DateTime.UtcNow;
        bool twice = clicked.Id == box.Id && now - clicked.When < DoubleClick;
        clicked = (box.Id, now);
        if (twice && (box.IsGroup || box.Look == "up"))
        {
            clicked = ("", now);
            Entered?.Invoke(box.Id);
            return;
        }
        if (!Scene.Boxes.Contains(box.Id) || ctrl) Select(Toggled(Scene.Boxes, box.Id, ctrl), ctrl ? [.. Scene.Arrows] : []);
        if (Scene.Boxes.Contains(box.Id)) DragChosen(Mouse);
    }

    /// <summary>Выделение после щелчка по одному: без Ctrl — только он, с Ctrl — добавить его или убрать.</summary>
    private static HashSet<T> Toggled<T>(HashSet<T> before, T one, bool ctrl)
    {
        if (!ctrl) return [one];
        var chosen = new HashSet<T>(before);
        if (!chosen.Remove(one)) chosen.Add(one);
        return chosen;
    }

    /// <summary>Ведут стрелку: она тянется за мышью.</summary>
    protected override void Hover(Vector2 at)
    {
        if (wire.Length > 0 && Scene.State.Box(wire) is { } from) Painter.Pull(StateLayout.Middle(Scene.Place(from)), Layout.ToField(at));
    }

    private void Key(string key)
    {
        if (key is "Delete" or "Backspace") RemoveWanted?.Invoke();
        else if (key is "f" or "а") Fit();
        else if (key == "Escape") StopWire();
    }
}
