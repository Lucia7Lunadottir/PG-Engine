using System.Numerics;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.Animation;

/// <summary>Правки кривой, о которых просит <see cref="CurveView"/>: записывает их окно — командами редактору (Ctrl+Z работает).</summary>
public interface ICurveEdits
{
    /// <summary>Ключи тянут: [время сейчас, новое время, новое значение] по порядку. gesture — одно движение мыши, одна отмена.</summary>
    void Drag(IReadOnlyList<object?[]> moves, string gesture);

    /// <summary>Вид кривой у ключей: "", auto, linear, step или наклоны {in, out}.</summary>
    void Mode(IReadOnlyList<double> times, object mode, string gesture);

    void Drop(IReadOnlyList<double> times);

    /// <summary>Новый ключ на кривой в эту секунду.</summary>
    void Add(double time);
}

/// <summary>
/// Кривые выбранной дорожки, как Graph Editor в Blender.
/// <para>
/// Мышь: ключ — выделить и тянуть (Shift — добавить к выделенным; тянутся все выделенные; Shift при переносе — только
/// вверх-вниз, Ctrl — только вбок); пустое место — бегунок времени, а потянула — рамка выделения; ручка — наклон;
/// средняя кнопка — двигать вид; колесо — масштаб значений, Ctrl+колесо — времени; двойной щелчок — новый ключ;
/// правая кнопка по ключу — вид кривой.
/// </para>
/// <para>Клавиши: Delete — удалить выделенные, F или Home — показать всё, A — выделить все ключи.
/// Подписи X Y Z справа сверху — показать и спрятать составляющую.</para>
/// </summary>
public sealed class CurveView : VisualElement
{
    /// <summary>Виды кривой в меню ключа: (что пишется в клип, ключ названия).</summary>
    public static readonly (string Mode, string Name)[] Modes = [("", "flat"), ("auto", "auto"), ("linear", "linear"), ("step", "step"), ("free", "free")];

    /// <summary>Столько точек надо потянуть по пустому месту, чтобы пошла рамка, а не бегунок.</summary>
    private const float BoxFrom = 4;

    private readonly CurveSpace space = new();
    private readonly CurvePainter painter;
    private readonly CurveMouse mouse;

    public CurveView(ICurveEdits edits)
    {
        painter = new CurvePainter(space);
        mouse = new CurveMouse(space, painter, edits) { Redraw = Redraw, Scrub = time => Scrubbed?.Invoke(time) };
        AddToClassList("an-curves");
        RegisterCallback<GeometryChangedEvent>(_ => Resize());
        RegisterCallback<PointerDownEvent>(e => mouse.Down(e.localPosition, e.button == 2, e.shiftKey));
        RegisterCallback<PointerMoveEvent>(e => { if (e.pressed) mouse.Move(e.localPosition, e.shiftKey, e.ctrlKey); });
        RegisterCallback<PointerUpEvent>(_ => mouse.Up());
        RegisterCallback<ContextClickEvent>(e => Context(e.localPosition, e.position));
        RegisterCallback<WheelEvent>(e => Wheel(e.delta, e.localPosition, e.ctrlKey));
        RegisterCallback<KeyDownEvent>(e => Key(e.key));
    }

    public CurveSpace Space => space;

    /// <summary>Бегунок передвинули (щелчок по пустому месту или по ключу).</summary>
    public event Action<double>? Scrubbed;

    /// <summary>Правая кнопка по ключу: меню вида кривой и где его показать (на странице окна).</summary>
    public event Action<PopupMenu, Vector2>? MenuWanted;

    /// <summary>Показать дорожку (track — её имя; пусто — ничего не выбрано).</summary>
    public void Show(string track, IReadOnlyList<CurveKey> keys, double length, bool smooth, double time)
    {
        space.Show(track, keys, length, smooth, mouse.Dragging);
        space.Time = time;
        Redraw();
    }

    public void ShowTime(double time)
    {
        space.Time = time;
        Redraw();
    }

    public void Redraw() => painter.Paint(this, mouse.Box);

    private void Resize()
    {
        (space.Width, space.Height) = (layout.width, layout.height);
        if (!space.ViewFixed) space.Fit();
        Redraw();
    }

    private void Context(Vector2 at, Vector2 onPage)
    {
        if (mouse.Find(at) is not { } found) return;
        space.Chosen = space.Keys[found.Key].Time;
        Redraw();
        MenuWanted?.Invoke(Menu(), onPage);
    }

    private void Wheel(float notches, Vector2 at, bool time)
    {
        double k = Math.Pow(1.2, -notches);
        if (time) space.ZoomTime(at.X, k);
        else space.ZoomValue(at.Y, k);
        space.ViewFixed = true;
        Redraw();
    }

    private void Key(string key)
    {
        switch (key.ToLowerInvariant())
        {
            case "delete" or "backspace":
                mouse.DropChosen();
                break;
            case "f" or "а" or "home":              // «а» — та же клавиша в русской раскладке
                space.ViewFixed = false;
                space.Fit();
                break;
            case "a" or "ф":
                foreach (var one in space.Keys)
                    foreach (int part in space.Visible()) space.Selection.Add(one.Time, part);
                break;
            default:
                return;
        }
        Redraw();
    }

    /// <summary>Меню ключа: вид кривой — у всех выделенных ключей (или у того, с которым работают).</summary>
    public PopupMenu Menu()
    {
        var menu = new PopupMenu();
        int n = space.Chosen is { } chosen ? space.Find(chosen) : -1;
        string now = n >= 0 ? space.Keys[n].Mode : "";
        foreach (var (mode, name) in Modes)
        {
            string mark = mode == now ? "✓ " : "   ";
            menu.Add(mark + EditorWords.Of($"anim.curve_{name}"), () => mouse.SetMode(mode));
        }
        return menu;
    }

    /// <summary>Сколько точек тянуть до рамки — нужно и <see cref="CurveMouse"/>.</summary>
    internal static float BoxStart => BoxFrom;
}
