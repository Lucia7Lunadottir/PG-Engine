using System.Numerics;
using PG.UIElements;

namespace PG.Editor.Animation;

/// <summary>
/// Что мышь делает на поле кривых: находит ключ или ручку под собой, тянет ключи, наклон, рамку выделения, вид
/// и бегунок. Сам клип не правит — просит <see cref="ICurveEdits"/>.
/// </summary>
public sealed class CurveMouse(CurveSpace space, CurvePainter painter, ICurveEdits edits)
{
    /// <summary>Под мышью: точка ключа или конец его ручки (Side −1 — левая, 1 — правая, 0 — сама точка).</summary>
    public readonly record struct Hit(int Key, int Part, int Side);

    private abstract record Held;
    private sealed record Scrubbing(Vector2 Start) : Held;
    private sealed record Boxing(Vector2 Start) : Held;
    private sealed record Panning(Vector2 Start, double Time, double Low, double High) : Held;
    private sealed record MovingKeys(Vector2 Start, GroupMove Move, double Grabbed, string Gesture) : Held;
    private sealed record TurningArm(Hit Arm, string Gesture) : Held;

    private const int DoubleClickMs = 400;
    private const float Reach = CurveSpace.Key + 5;

    private Held? held;
    private bool shiftNow;
    private long lastDown;
    private Vector2 lastAt;

    /// <summary>Перерисовать поле. Ставит <see cref="CurveView"/>.</summary>
    public Action Redraw { get; init; } = () => { };

    /// <summary>Передвинуть бегунок времени.</summary>
    public Action<double> Scrub { get; init; } = _ => { };

    /// <summary>Рамка выделения, пока её тянут.</summary>
    public Rect? Box { get; private set; }

    /// <summary>Мышь сейчас что-то тянет.</summary>
    public bool Dragging => held is not null;

    private static float Manhattan(Vector2 v) => MathF.Abs(v.X) + MathF.Abs(v.Y);

    private static string NewGesture() => $"{Environment.TickCount64}-{Random.Shared.Next(1000)}";

    /// <summary>Что под мышью: сначала ручки ключа, с которым работают, потом точки ключей.</summary>
    public Hit? Find(Vector2 at)
    {
        var shown = space.Visible();
        int chosen = space.Chosen is { } time ? space.Find(time) : -1;
        if (chosen >= 0 && space.Keys[chosen].Free)
            foreach (int part in shown)
                foreach (int side in (int[])[-1, 1])
                    if (Manhattan(space.ArmEnd(chosen, part, side) - at) <= Reach) return new Hit(chosen, part, side);
        for (int n = 0; n < space.Keys.Count; n++)
            foreach (int part in shown)
                if (Manhattan(space.Point(n, part) - at) <= Reach) return new Hit(n, part, 0);
        return null;
    }

    // --- нажали, тянут, отпустили ---------------------------------------------------------------------

    public void Down(Vector2 at, bool middle, bool shift)
    {
        shiftNow = shift;
        if (middle)
        {
            held = new Panning(at, space.Start, space.Low, space.High);
            space.ViewFixed = true;
            return;
        }
        if (Channel(at)) return;
        var found = Find(at);
        if (Twice(at) && space.Keys.Count > 0 && found is null)       // двойной щелчок по пустому месту — новый ключ на кривой
        {
            edits.Add(space.TimeAt(at.X));
            return;
        }
        if (found is { Side: 0 } key) PressKey(key, at, shift);
        else if (found is { } arm) held = new TurningArm(arm, NewGesture());
        else
        {
            if (!shift) space.Selection.Clear();
            space.Chosen = null;
            held = new Scrubbing(at);
            Scrub(space.TimeAt(at.X));
        }
        Redraw();
    }

    private bool Twice(Vector2 at)
    {
        long now = Environment.TickCount64;
        bool twice = now - lastDown <= DoubleClickMs && Vector2.Distance(at, lastAt) <= 5;
        (lastDown, lastAt) = (twice ? 0 : now, at);
        return twice;
    }

    private void PressKey(Hit found, Vector2 at, bool shift)
    {
        double time = space.Keys[found.Key].Time;
        if (shift) space.Selection.Toggle(time, found.Part);
        else if (!space.Selection.Has(time, found.Part)) space.Selection.Only(time, found.Part);
        space.Chosen = time;
        held = space.Selection.Any ? new MovingKeys(at, new GroupMove(space), Math.Round(time, 4), NewGesture()) : null;
        Scrub(time);
    }

    /// <summary>Щелчок по подписи X, Y или Z: спрятать или показать составляющую.</summary>
    private bool Channel(Vector2 at)
    {
        foreach (var (part, rect) in painter.ChannelBoxes())
        {
            if (!rect.Contains(at)) continue;
            if (!space.Hidden.Remove(part)) space.Hidden.Add(part);
            Redraw();
            return true;
        }
        return false;
    }

    public void Move(Vector2 at, bool shift, bool ctrl)
    {
        shiftNow = shift;
        switch (held)
        {
            case Scrubbing s when Manhattan(at - s.Start) > CurveView.BoxStart && s.Start.Y > CurveSpace.Top:     // потянула по пустому месту — рамка
                held = new Boxing(s.Start);
                Box = Frame(s.Start, at);
                break;
            case Scrubbing:
                Scrub(space.TimeAt(at.X));
                break;
            case Boxing b:
                Box = Frame(b.Start, at);
                break;
            case Panning p:
                space.Pan(p.Time, p.Low, p.High, at.X - p.Start.X, at.Y - p.Start.Y);
                break;
            case MovingKeys k:
                MoveKeys(k, at, shift, ctrl);
                break;
            case TurningArm a:
                TurnArm(a, at);
                break;
            default:
                return;
        }
        Redraw();
    }

    private static Rect Frame(Vector2 a, Vector2 b) => new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    /// <summary>Shift — только вверх-вниз, Ctrl — только вбок.</summary>
    private void MoveKeys(MovingKeys k, Vector2 at, bool shift, bool ctrl)
    {
        double dt = shift ? 0 : space.TimeAt(at.X) - space.TimeAt(k.Start.X);
        double dv = ctrl ? 0 : space.ValueAt(at.Y) - space.ValueAt(k.Start.Y);
        edits.Drag(k.Move.To(dt, dv), k.Gesture);
        if (k.Move.Now.TryGetValue(k.Grabbed, out double now)) space.Chosen = now;      // ручки и меню — у ключа под мышью, где он теперь
        if (space.Chosen is { } chosen) Scrub(chosen);
    }

    /// <summary>Ручку тянут: наклон кривой в ключе. Обе ручки лежат на одной прямой — кривая без излома.</summary>
    private void TurnArm(TurningArm a, Vector2 at)
    {
        var (n, part, side) = a.Arm;
        if (n >= space.Keys.Count) return;
        var (sx, sy) = space.Scale();
        var way = at - space.Point(n, part);
        if (way.X * side < 2) return;
        double slope = Math.Round(-way.Y / sy / (way.X / sx), 4);
        var key = space.Keys[n];
        var slopes = ClipCurves.Slopes(space.Keys, n);
        var back = (double[])slopes.In.Clone();
        var forth = (double[])slopes.Out.Clone();
        back[part] = forth[part] = slope;
        edits.Mode([key.Time], Arms(key, back, forth), "arm/" + a.Gesture);
    }

    private static Dictionary<string, object> Arms(CurveKey key, double[] back, double[] forth) =>
        key.Many ? new() { ["in"] = back, ["out"] = forth } : new() { ["in"] = back[0], ["out"] = forth[0] };

    public void Up()
    {
        if (held is MovingKeys k) space.Selection.Moved(k.Move.Now);
        else if (held is Boxing && Box is { } box) SelectBox(box, shiftNow);
        held = null;
        Box = null;
        if (!space.ViewFixed) space.Fit();
        Redraw();
    }

    private void SelectBox(Rect box, bool add)
    {
        if (!add) space.Selection.Clear();
        for (int n = 0; n < space.Keys.Count; n++)
            foreach (int part in space.Visible())
                if (box.Contains(space.Point(n, part))) space.Selection.Add(space.Keys[n].Time, part);
        var times = space.Selection.Times();
        space.Chosen = times.Count == 1 ? times[0] : null;
    }

    // --- клавиши и меню -------------------------------------------------------------------------------

    /// <summary>Ключи, к которым относится действие: выделенные; ничего не выделено — тот, с которым работают.</summary>
    private List<double> Meant()
    {
        var times = space.Selection.Times();
        if (times.Count == 0 && space.Chosen is { } chosen) times.Add(chosen);
        return times;
    }

    /// <summary>Delete: удалить выделенные ключи.</summary>
    public void DropChosen()
    {
        var times = Meant();
        space.Selection.Clear();
        space.Chosen = null;
        if (times.Count > 0) edits.Drop(times);
    }

    /// <summary>Вид кривой у выделенных ключей. «Свободно» начинает с наклонов, которые видны сейчас.</summary>
    public void SetMode(string mode)
    {
        var times = Meant();
        string gesture = "mode/" + NewGesture();
        if (mode != "free")
        {
            if (times.Count > 0) edits.Mode(times, mode, gesture);
            return;
        }
        var keys = space.Keys;                      // наклоны считаем по ключам, какими они были до правки
        foreach (double time in times)
        {
            int n = space.Find(time);
            if (n < 0) continue;
            var slopes = ClipCurves.Slopes(keys, n);
            edits.Mode([time], Arms(keys[n], slopes.In, slopes.Out), gesture);
        }
    }
}
