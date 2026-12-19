using System.Numerics;
using PG.UIElements;

namespace PG.Editor.Graphs;

/// <summary>
/// Общее поле узлов — одно для всех графов и для «Аниматора» (её 19.12: «единое API, а не 200000000 одинаковых вариаций»).
/// Здесь то, что у всех полей одинаково: средняя кнопка двигает вид, колесо меняет масштаб, выделенное тащат мышью,
/// по пустому месту тянут рамку выделения. Что под мышью, как выглядят узлы и связи и что значит щелчок —
/// у наследника: <see cref="GraphField"/> (кружки и провода), <c>StateField</c> (плашки и стрелки).
/// </summary>
public abstract class NodeField : VisualElement
{
    private NodeGesture? gesture;

    protected NodeField()
    {
        AddToClassList("gr-field");
        RegisterCallback<PointerDownEvent>(Down);
        RegisterCallback<PointerMoveEvent>(Move);
        RegisterCallback<PointerUpEvent>(e => Up(e.localPosition));
        RegisterCallback<WheelEvent>(e => Wheel(e.delta, e.localPosition));
    }

    /// <summary>Вид поля: сдвиг и масштаб.</summary>
    public GraphLayout Layout { get; } = new();

    /// <summary>Лист, на котором всё нарисовано, и рамка выделения.</summary>
    public abstract NodeSheet Sheet { get; }

    /// <summary>Где мышь сейчас (точка окна).</summary>
    protected Vector2 Mouse { get; private set; }

    /// <summary>Сейчас что-то делают мышью с зажатой кнопкой.</summary>
    protected bool Busy => gesture is not null;

    /// <summary>Начать жест: он получает движения мыши до отпускания.</summary>
    protected void Begin(NodeGesture started) => gesture = started;

    /// <summary>Забыть недоделанный жест: редактор прислал поле заново.</summary>
    protected void Forget() => gesture = null;

    // --- что общим жестам нужно от поля ------------------------------------------------------------

    /// <summary>Что выделено.</summary>
    public abstract IReadOnlyCollection<string> Chosen { get; }

    /// <summary>Узлы, которые сейчас тащат: где они, пока редактор не записал.</summary>
    public abstract Dictionary<string, Vector2> Dragged { get; }

    /// <summary>Что поедет, если тащить выделенное, и откуда.</summary>
    public abstract Dictionary<string, Vector2> DragStart();

    /// <summary>Узлы переехали: подвинуть их на листе.</summary>
    public abstract void ShowDragged(IReadOnlyCollection<string> ids);

    /// <summary>Узлы отпустили: start — где они были до перетаскивания.</summary>
    public abstract void Dropped(IReadOnlyDictionary<string, Vector2> start);

    /// <summary>Что задел прямоугольник на поле (выделение рамкой).</summary>
    public abstract IEnumerable<string> Touched(Rect band);

    /// <summary>Рамку выделения отпустили: выделить это.</summary>
    public abstract void ChooseBand(HashSet<string> ids);

    /// <summary>Вид подвинули или увеличили.</summary>
    protected virtual void ViewChanged() { }

    /// <summary>Нажали левой или правой кнопкой (средняя — всегда сдвиг вида).</summary>
    protected abstract void Press(PointerDownEvent e);

    /// <summary>Мышь ходит без нажатых кнопок.</summary>
    protected virtual void Hover(Vector2 at) { }

    /// <summary>Тащить выделенное от этой точки.</summary>
    protected void DragChosen(Vector2 from) => Begin(new DragNodes(this, from));

    /// <summary>Рамка выделения от этой точки; add — добавить к выделенному.</summary>
    protected void Band(Vector2 from, bool add) => Begin(new BandNodes(this, from, add));

    // --- мышь -------------------------------------------------------------------------------------

    private void Down(PointerDownEvent e)
    {
        Mouse = e.localPosition;
        if (e.button == 2)
        {
            Begin(new PanNodes(this, e.localPosition));
            return;
        }
        Press(e);
    }

    private void Move(PointerMoveEvent e)
    {
        Mouse = e.localPosition;
        if (e.pressed) gesture?.Move(Mouse);
        else Hover(Mouse);
    }

    private void Up(Vector2 at)
    {
        var done = gesture;
        gesture = null;
        done?.Up(at);
    }

    private void Wheel(float notches, Vector2 at)
    {
        Layout.ZoomAt(notches, at);
        Sheet.View();
        ViewChanged();
    }

    /// <summary>Сдвиг вида кончился: сказать наследнику.</summary>
    public void Panned() => ViewChanged();
}
