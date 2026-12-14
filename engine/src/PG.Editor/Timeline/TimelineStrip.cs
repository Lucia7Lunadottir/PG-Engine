using System.Numerics;
using PG.UIElements;

namespace PG.Editor.Timeline;

/// <summary>
/// Лента окна Timeline — элемент PG UI: показывает открытый файл и слушает мышь. Сама файл не правит: говорит событиями,
/// что сделали (выбрали, потянули, попросили меню), а записывает окно (<see cref="TimelineWindow"/>).
/// <para>
/// Клип таскают за середину и растягивают за края; ключи — по времени. Колесо — прокрутка по времени, с Ctrl — масштаб.
/// Правая кнопка — меню. Delete — удалить выбранное. Замок на дорожке запрещает двигать и удалять её клипы.
/// </para>
/// </summary>
public sealed class TimelineStrip : VisualElement
{
    private readonly StripPainter painter;
    private TimelineDocument doc = new();
    private Drag? drag;

    /// <summary>Что тянут: часть клипа (body, left, right) или бегунок (time); где схватили и каким клип был.</summary>
    private sealed record Drag(string Part, int Track, int Item, double Grab, double Start, double End);

    public TimelineStrip()
    {
        painter = new StripPainter(Layout);
        AddToClassList("tl-strip");
        RegisterCallback<GeometryChangedEvent>(_ => Redraw());      // линейка рисуется до правого края: окно стало шире — дорисовать
        RegisterCallback<PointerDownEvent>(e => Down(e.localPosition));
        RegisterCallback<PointerMoveEvent>(e => { if (e.pressed) Move(e.localPosition); });
        RegisterCallback<PointerUpEvent>(_ => Up());
        RegisterCallback<ContextClickEvent>(e => Context(e.localPosition, e.position));
        RegisterCallback<WheelEvent>(e => Wheel(e.delta, e.localPosition.X, e.ctrlKey));
        RegisterCallback<KeyDownEvent>(e => Key(e.key));
    }

    public StripLayout Layout { get; } = new();

    /// <summary>Где бегунок, секунд.</summary>
    public double Time { get; private set; }

    /// <summary>Что выбрано: дорожка и точка на ней (−1 — сама дорожка или ничего).</summary>
    public (int Track, int Item) Chosen { get; set; } = (-1, -1);

    /// <summary>Имя объекта сцены по его номеру — для шапки дорожки. Даёт окно.</summary>
    public Func<string, string> NameOf { get; set; } = _ => "";

    /// <summary>Бегунок передвинули по линейке.</summary>
    public event Action<double>? Scrubbed;

    /// <summary>Выбрали дорожку и точку (−1 — саму дорожку).</summary>
    public event Action<int, int>? Picked;

    /// <summary>Просят новый клип: дорожка и секунда (двойное место — «＋» в шапке ставит на бегунок).</summary>
    public event Action<int, double>? AddWanted;

    /// <summary>Delete на выбранном.</summary>
    public event Action<int, int>? RemoveWanted;

    /// <summary>Клип начали тянуть: окну пора запомнить шаг отмены.</summary>
    public event Action? DragStarted;

    /// <summary>Клип тянут: дорожка, точка, новое начало и новая длина (null — не менялось).</summary>
    public event Action<int, int, double?, double?>? Placed;

    /// <summary>Клип отпустили.</summary>
    public event Action? Dropped;

    /// <summary>В шапке дорожки нажали глаз (muted) или замок (locked).</summary>
    public event Action<int, string>? FlagToggled;

    /// <summary>Правая кнопка: дорожка, точка, секунда под мышью и где показать меню (на странице окна).</summary>
    public event Action<int, int, double, Vector2>? MenuWanted;

    /// <summary>Нажали «＋» в углу: где показать меню видов дорожек.</summary>
    public event Action<Vector2>? AddTrackWanted;

    /// <summary>Показать этот файл.</summary>
    public void Show(TimelineDocument document)
    {
        doc = document;
        Redraw();
    }

    /// <summary>Поставить бегунок.</summary>
    public void ShowTime(double time)
    {
        Time = Math.Max(0, time);
        Redraw();
    }

    /// <summary>Перерисовать: файл или вид поменялись.</summary>
    public void Redraw() => painter.Paint(this, doc, new StripState(Time, Chosen.Track, Chosen.Item, NameOf));

    private bool Locked(int row) => row >= 0 && row < doc.Tracks.Count && doc.Track(row)["locked"]?.GetValue<bool>() == true;

    private double Snapped(double time, (int, int) skip) => Layout.Snapped(doc, time, Time, skip);

    // --- мышь ----------------------------------------------------------------------------------------

    private void Down(Vector2 at)
    {
        if (at.Y < StripLayout.Ruler)
        {
            if (at.X >= StripLayout.Names) Scrub(at.X);
            else if (StripLayout.AddTrackBox.Contains(at)) AddTrackWanted?.Invoke(new Vector2(layout.x + StripLayout.AddTrackBox.x, layout.y + StripLayout.Ruler));
            return;
        }
        int row = StripLayout.RowAt(at.Y, doc.Tracks.Count);
        if (row < 0) return;
        if (at.X < StripLayout.Names && HeaderButton(row, at)) return;
        var (item, part) = Layout.Hit(doc.Track(row), at);
        bool again = Twice(at);
        Chosen = (row, item);
        Picked?.Invoke(row, item);
        if (again && item < 0 && at.X >= StripLayout.Names && !Locked(row))        // двойной щелчок по пустому месту — новый клип здесь
        {
            AddWanted?.Invoke(row, Snapped(Layout.TimeAt(at.X), (-1, -1)));
            return;
        }
        if (item >= 0 && !Locked(row))
        {
            var (start, end) = TimelineDocument.Span(TimelineDocument.Spots(doc.Track(row))[item]!);
            drag = new Drag(part, row, item, Layout.TimeAt(at.X) - start, start, end);
            DragStarted?.Invoke();
        }
        Redraw();
    }

    private const int DoubleClickMs = 400;
    private const float DoubleClickReach = 5;
    private long lastDown;
    private Vector2 lastAt;

    /// <summary>Это второй щелчок подряд на том же месте (двойной щелчок)?</summary>
    private bool Twice(Vector2 at)
    {
        long now = Environment.TickCount64;
        bool twice = now - lastDown <= DoubleClickMs && Vector2.Distance(at, lastAt) <= DoubleClickReach;
        (lastDown, lastAt) = (twice ? 0 : now, at);
        return twice;
    }

    private void Scrub(float x)
    {
        drag = new Drag("time", -1, -1, 0, 0, 0);
        Time = Layout.TimeAt(x);
        Scrubbed?.Invoke(Time);
        Redraw();
    }

    /// <summary>Нажали кнопку в шапке дорожки: true — да (выбор дорожки при этом не меняется).</summary>
    private bool HeaderButton(int row, Vector2 at)
    {
        foreach (var which in StripLayout.Buttons)
        {
            var box = StripLayout.ButtonBox(row, which);
            var roomy = new Rect(box.x - 3, box.y - 3, box.width + 6, box.height + 6);
            if (!roomy.Contains(at)) continue;
            if (which != "add") FlagToggled?.Invoke(row, which);
            else if (!Locked(row)) AddWanted?.Invoke(row, Snapped(Time, (-1, -1)));     // новый клип — на бегунке
            return true;
        }
        return false;
    }

    private void Move(Vector2 at)
    {
        if (drag is not { } d) return;
        if (d.Part == "time")
        {
            Time = Layout.TimeAt(at.X);
            Scrubbed?.Invoke(Time);
            Redraw();
            return;
        }
        double now = Layout.TimeAt(at.X);
        var self = (d.Track, d.Item);
        if (d.Part == "body")
            Placed?.Invoke(d.Track, d.Item, Snapped(now - d.Grab, self), null);
        else if (d.Part == "left")
        {
            double begin = Math.Min(Snapped(now, self), d.End - TimelineEdits.Shortest);
            Placed?.Invoke(d.Track, d.Item, begin, d.End - begin);
        }
        else
            Placed?.Invoke(d.Track, d.Item, null, Math.Max(TimelineEdits.Shortest, Snapped(now, self) - d.Start));
        Redraw();
    }

    private void Up()
    {
        if (drag is { Part: not "time" }) Dropped?.Invoke();
        drag = null;
    }

    private void Context(Vector2 at, Vector2 onPage)
    {
        int row = StripLayout.RowAt(at.Y, doc.Tracks.Count);
        int item = row >= 0 ? Layout.Hit(doc.Track(row), at).Item : -1;
        Chosen = (row, item);
        if (row >= 0) Picked?.Invoke(row, item);
        Redraw();
        MenuWanted?.Invoke(row, item, Snapped(Layout.TimeAt(at.X), (-1, -1)), onPage);
    }

    private void Wheel(float notches, float x, bool zoom)
    {
        if (zoom) Layout.Zoom(notches, x);
        else Layout.Scroll(notches);
        Redraw();
    }

    private void Key(string key)
    {
        bool delete = key is "Delete" or "Backspace";
        if (!delete || Chosen.Track < 0 || Locked(Chosen.Track)) return;
        RemoveWanted?.Invoke(Chosen.Track, Chosen.Item);
    }
}
