using System.Globalization;
using System.Numerics;
using PG.Editor.Timeline;
using PG.UIElements;

namespace PG.Editor.Animation;

/// <summary>Дорожка клипа в ленте ключей: подпись и время её ключей.</summary>
public sealed record LaneRow(string Title, double[] Keys);

/// <summary>
/// Лента ключей окна «Анимация» (клип одной модели): линейка секунд, дорожки с ключами-ромбиками, бегунок.
/// Сама ничего не пишет — событиями говорит, куда перемотали, какой ключ сдвинули или удалили.
/// <para>Щелчок по дорожке выбирает её; по ключу — выбирает ключ и перематывает к нему; ключ тянут по времени;
/// Delete — удалить выбранный ключ; колесо — прокрутить дорожки, если они не помещаются.</para>
/// </summary>
public sealed class KeyLane : VisualElement
{
    public const float Ruler = 26;
    public const float RowHeight = 24;
    public const float Names = 150;
    public const float Edge = 14;
    public const float Key = 6;

    private static readonly double[] Steps = [.05, .1, .25, .5, 1, 2, 5, 10, 30, 60];

    private IReadOnlyList<LaneRow> rows = [];
    private double length = 1;
    private double time;
    private (int Row, double Time)? chosen;
    private double? drag;
    private int picked = -1;
    private float scroll;               // на сколько точек дорожки прокручены вверх

    public KeyLane()
    {
        AddToClassList("an-lane");
        RegisterCallback<GeometryChangedEvent>(_ => Redraw());
        RegisterCallback<PointerDownEvent>(e => { if (e.button == 0) Down(e.localPosition); });
        RegisterCallback<PointerMoveEvent>(e => { if (e.pressed && e.button == 0) Move(e.localPosition); });
        RegisterCallback<PointerUpEvent>(_ => Up());
        RegisterCallback<KeyDownEvent>(e => Pressed(e.key));
        RegisterCallback<WheelEvent>(e => Scroll(-e.delta * RowHeight * 2));
    }

    /// <summary>Бегунок передвинули.</summary>
    public event Action<double>? Scrubbed;

    /// <summary>Ключ перенесли: дорожка, откуда, куда.</summary>
    public event Action<int, double, double>? KeyMoved;

    public event Action<int, double>? KeyRemoved;

    /// <summary>Щёлкнули по дорожке.</summary>
    public event Action<int>? RowPicked;

    /// <summary>Выбранный ключ: дорожка и его время.</summary>
    public (int Row, double Time)? Chosen => chosen;

    /// <summary>Показать дорожки клипа; length — длина клипа в секундах.</summary>
    public void Show(IReadOnlyList<LaneRow> shown, double clipLength, double at)
    {
        rows = shown;
        length = Math.Max(.01, clipLength);
        time = at;
        if (chosen is { } c && (c.Row >= rows.Count || !rows[c.Row].Keys.Any(k => Math.Abs(k - c.Time) < 1e-6))) chosen = null;
        Scroll(0);
    }

    public void ShowTime(double at)
    {
        time = at;
        Redraw();
    }

    // --- время и место --------------------------------------------------------------------------------

    private float Room => Math.Max(1, layout.width - Names - 2 * Edge);

    /// <summary>Секунда → x на ленте (слева место под названия).</summary>
    public float XOf(double at) => (float)(Names + Edge + at / length * Room);

    /// <summary>x на ленте → секунда (в пределах клипа).</summary>
    public double TimeAt(float x) => Math.Clamp((x - Names - Edge) / Room, 0, 1) * length;

    /// <summary>Середина дорожки по высоте (пока дорожки не прокручены).</summary>
    public static float YOf(int row) => Ruler + RowHeight * row + RowHeight / 2;

    /// <summary>Прокрутить дорожки на столько точек (0 — только поправить, если дорожек стало меньше) и перерисовать.</summary>
    private void Scroll(float by)
    {
        float hidden = Ruler + RowHeight * rows.Count - layout.height;
        scroll = Math.Clamp(scroll + by, 0, Math.Max(0, hidden));
        Redraw();
    }

    private (int Row, double Time)? KeyAt(Vector2 at)
    {
        for (int row = 0; row < rows.Count; row++)
            foreach (double key in rows[row].Keys)
                if (MathF.Abs(at.X - XOf(key)) <= Key + 3 && MathF.Abs(at.Y - YOf(row) + scroll) <= RowHeight / 2) return (row, key);
        return null;
    }

    // --- мышь и клавиши -------------------------------------------------------------------------------

    /// <summary>Нажали: дорожка становится выбранной; на ключе — выбрать его и перемотать к нему, иначе — перемотать сюда.</summary>
    private void Down(Vector2 at)
    {
        int row = (int)MathF.Floor((at.Y - Ruler + scroll) / RowHeight);
        if (row >= 0 && row < rows.Count && at.Y >= Ruler)
        {
            picked = row;
            RowPicked?.Invoke(row);
        }
        chosen = KeyAt(at);
        if (chosen is { } key) Scrubbed?.Invoke(key.Time);
        else if (at.X > Names) Scrubbed?.Invoke(TimeAt(at.X));
        Redraw();
    }

    /// <summary>Тянут: выбранный ключ — по времени, иначе — бегунок.</summary>
    private void Move(Vector2 at)
    {
        if (chosen is null)
        {
            Scrubbed?.Invoke(TimeAt(at.X));
            return;
        }
        drag = TimeAt(at.X);
        Redraw();
    }

    /// <summary>Отпустили ключ на новом месте: окно запишет (с Ctrl+Z).</summary>
    private void Up()
    {
        if (chosen is { } key && drag is { } to)
        {
            chosen = null;
            drag = null;
            KeyMoved?.Invoke(key.Row, key.Time, Math.Round(to, 3));
        }
        drag = null;
        Redraw();
    }

    private void Pressed(string key)
    {
        if (key is not ("Delete" or "Backspace") || chosen is not { } mine) return;
        chosen = null;
        KeyRemoved?.Invoke(mine.Row, mine.Time);
    }

    // --- рисование ------------------------------------------------------------------------------------

    /// <summary>Перерисовать: фон, линейка, дорожки с ключами, бегунок.</summary>
    public void Redraw()
    {
        Clear();
        float wide = layout.width;
        float tall = Math.Max(layout.height, Ruler + RowHeight * 2);
        for (int row = 0; row < rows.Count; row++) Track(row, wide);
        Add(StripShapes.Box(new Rect(0, 0, wide, Ruler), "tl-ruler"));         // линейка — поверх прокрученных дорожек
        RulerMarks(tall);
        float x = XOf(time);
        Add(StripShapes.Box(new Rect(x - 1, 0, 2, tall), "an-accent"));
        Add(StripShapes.Box(new Rect(x - 6, 0, 12, 9), "an-accent tl-playhead-top"));
    }

    /// <summary>Линейка секунд: шаг меток под длину клипа и ширину окна.</summary>
    private void RulerMarks(float tall)
    {
        double step = Steps.FirstOrDefault(s => s / length * Room >= 60, Steps[^1]);
        int count = Math.Min(400, (int)(length / step + 1e-6));
        for (int n = 0; n <= count; n++)
        {
            float x = XOf(n * step);
            Add(StripShapes.Box(new Rect(x, Ruler - 7, 1, tall - Ruler + 7), "an-grid"));
            Add(StripShapes.Text(new Rect(x - 30, 4, 60, Ruler - 10), (n * step).ToString("G6", CultureInfo.InvariantCulture), "tl-dim tl-center"));
        }
    }

    /// <summary>Одна дорожка: название слева и её ключи; выбранная дорожка подсвечена.</summary>
    private void Track(int row, float wide)
    {
        float top = Ruler + RowHeight * row - scroll;
        if (top + RowHeight < Ruler) return;            // прокручена под линейку
        if (row == picked) Add(StripShapes.Box(new Rect(0, top, wide, RowHeight), "an-row-on"));
        Add(StripShapes.Box(new Rect(0, top + RowHeight, wide, 1), "an-row-line"));
        Add(StripShapes.Text(new Rect(8, top + 4, Names - 12, RowHeight - 6), rows[row].Title, "tl-name"));
        foreach (double key in rows[row].Keys)
        {
            bool mine = chosen is { } c && c.Row == row && Math.Abs(c.Time - key) < 1e-9;
            double at = mine && drag is { } moved ? moved : key;
            Add(StripShapes.Diamond(new Vector2(XOf(at), top + RowHeight / 2), Key, mine ? "an-accent" : "an-key"));
        }
    }
}
