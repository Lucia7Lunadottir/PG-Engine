using System.Numerics;
using PG.UIElements;

namespace PG.Editor.Animators;

/// <summary>Что делают мышью на поле «Аниматора», пока кнопка зажата. Поле создаёт жест при нажатии и зовёт его до отпускания.</summary>
public abstract class StateGesture(StateField field)
{
    protected StateField Field { get; } = field;

    /// <summary>Мышь сдвинулась: at — точка окна.</summary>
    public abstract void Move(Vector2 at);

    /// <summary>Кнопку отпустили.</summary>
    public virtual void Up(Vector2 at) { }
}

/// <summary>Средняя кнопка: двигают вид.</summary>
public sealed class PanStates(StateField field, Vector2 from) : StateGesture(field)
{
    private Vector2 last = from;

    public override void Move(Vector2 at)
    {
        Field.Layout.Pan += at - last;
        last = at;
        Field.Painter.View();
    }
}

/// <summary>
/// Тащат выделенные плашки. Отпустили — редактор записывает новые места состояний и групп одной отменой;
/// места Entry, Any State и Exit в файл не пишутся — их помнит само поле.
/// </summary>
public sealed class MoveStates : StateGesture
{
    private readonly Vector2 grab;
    private readonly Dictionary<string, Vector2> start = [];

    public MoveStates(StateField field, Vector2 from) : base(field)
    {
        grab = field.Layout.ToField(from);
        var scene = field.Scene;
        foreach (var box in scene.State.Boxes.Where(b => scene.Boxes.Contains(b.Id))) start[box.Id] = scene.Place(box);
    }

    public override void Move(Vector2 at)
    {
        var shift = Field.Layout.ToField(at) - grab;
        shift = new Vector2(MathF.Round(shift.X), MathF.Round(shift.Y));       // целые точки поля: в файле — ровные числа
        foreach (var (id, was) in start) Field.Scene.Moved[id] = was + shift;
        Field.Painter.Moved(start.Keys, Field.Scene);
    }

    public override void Up(Vector2 at)
    {
        var scene = Field.Scene;
        var places = new Dictionary<string, Vector2>();
        foreach (var (id, was) in start)
        {
            if (!scene.Moved.TryGetValue(id, out var now) || now == was) continue;
            if (scene.State.Box(id) is { Fixed: true }) scene.Pin(id, now);
            else places[id] = now;
        }
        if (places.Count > 0) Field.TellMoved(places);
    }
}

/// <summary>Рамка выделения по пустому месту: все плашки, которые она задела. С Ctrl — добавить к уже выделенным.</summary>
public sealed class BandStates(StateField field, Vector2 from, bool add) : StateGesture(field)
{
    private readonly HashSet<string> before = add ? [.. field.Scene.Boxes] : [];

    private Rect Box(Vector2 at) => new(Math.Min(from.X, at.X), Math.Min(from.Y, at.Y), MathF.Abs(at.X - from.X), MathF.Abs(at.Y - from.Y));

    public override void Move(Vector2 at) => Field.Painter.Band(Box(at));

    public override void Up(Vector2 at)
    {
        Field.Painter.Band(null);
        var box = Box(at);
        var a = Field.Layout.ToField(new Vector2(box.x, box.y));
        var b = Field.Layout.ToField(new Vector2(box.x + box.width, box.y + box.height));
        var chosen = new HashSet<string>(before);
        if (box.width > 3 || box.height > 3) chosen.UnionWith(Field.Scene.Touched(new Rect(a.X, a.Y, b.X - a.X, b.Y - a.Y)));
        Field.Select(chosen, []);
    }
}
