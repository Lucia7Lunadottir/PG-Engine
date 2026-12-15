using System.Numerics;

namespace PG.Editor;

/// <summary>
/// Что делают, пока кнопка мыши зажата над полем с видом (холст интерфейса, страница HTML). Жест начинается не сразу:
/// пока мышь не ушла на несколько точек, это щелчок (<see cref="Moved"/> = false).
/// </summary>
public abstract class FieldGesture(FieldView view, Vector2 start)
{
    /// <summary>На сколько точек окна надо сдвинуть мышь, чтобы щелчок стал перетаскиванием.</summary>
    private const float Start = 4;

    protected FieldView View => view;

    /// <summary>Где нажали, в точках поля.</summary>
    protected Vector2 Pressed { get; } = view.ToField(start);

    /// <summary>Мышь уже сдвинули: это перетаскивание, а не щелчок.</summary>
    protected bool Moved { get; private set; }

    public void Move(Vector2 at, bool ctrl, bool shift)
    {
        if (!Moved && Vector2.Distance(at, start) < Start) return;
        Moved = true;
        Drag(at, view.ToField(at) - Pressed, ctrl, shift);
    }

    /// <summary>Мышь сдвинули: at — в точках окна, way — на сколько от нажатия в точках поля.</summary>
    protected abstract void Drag(Vector2 at, Vector2 way, bool ctrl, bool shift);

    public virtual void Up(Vector2 at)
    {
    }

    protected static float Round(float value) => MathF.Round(value, 2);
}

/// <summary>Средняя кнопка: двигать вид. changed — сказать полю, что вид поменялся.</summary>
public sealed class PanView(FieldView view, Vector2 start, Action changed) : FieldGesture(view, start)
{
    private readonly Vector2 pan = view.Pan;
    private readonly Vector2 from = start;

    protected override void Drag(Vector2 at, Vector2 way, bool ctrl, bool shift)
    {
        View.Pan = pan + at - from;
        changed();
    }
}
