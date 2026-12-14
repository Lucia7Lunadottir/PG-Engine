using System.Numerics;

namespace PG.Editor.Animation;

/// <summary>
/// Где на поле кривых какое время и значение. Видно «окно»: по времени — от <see cref="Start"/> на <see cref="Span"/> секунд,
/// по значению — от <see cref="Low"/> до <see cref="High"/>. Здесь же то, что выбрано: ключи, составляющие X Y Z.
/// </summary>
public sealed class CurveSpace
{
    /// <summary>Слева — подписи значений.</summary>
    public const float Left = 54;
    public const float Edge = 16;
    /// <summary>Сверху — полоса времени.</summary>
    public const float Top = 22;
    /// <summary>Радиус точки ключа.</summary>
    public const float Key = 6;
    /// <summary>Длина ручки наклона, в точках экрана.</summary>
    public const float Arm = 46;

    /// <summary>Цвета составляющих: X, Y, Z.</summary>
    public static readonly string[] Colors = ["#e5626e", "#6fbf73", "#5c9ded"];

    public IReadOnlyList<CurveKey> Keys { get; private set; } = [];

    /// <summary>Настройка клипа «плавно»: обычные ключи идут кривой, а не прямой.</summary>
    public bool Smooth { get; private set; } = true;

    public double Length { get; private set; } = 1;
    public double Time { get; set; }
    public double Low { get; set; } = -1;
    public double High { get; set; } = 1;
    public double Start { get; set; }
    public double Span { get; set; } = 1;

    /// <summary>Время ключа, с которым работают ручки и меню.</summary>
    public double? Chosen { get; set; }

    /// <summary>Вид подвинули или увеличили руками: сам он больше не подстраивается (F — снова показать всё).</summary>
    public bool ViewFixed { get; set; }

    /// <summary>Спрятанные составляющие (0 X, 1 Y, 2 Z).</summary>
    public HashSet<int> Hidden { get; } = [];

    public KeySelection Selection { get; } = new();

    /// <summary>Размер поля на экране.</summary>
    public float Width { get; set; } = 400;
    public float Height { get; set; } = 160;

    private string shown = "";

    /// <summary>Показать дорожку. track — её имя: сменилась — выделение и вид сбрасываются. dragging — ключи сейчас тянут.</summary>
    public void Show(string track, IReadOnlyList<CurveKey> keys, double length, bool smooth, bool dragging)
    {
        if (track != shown)
        {
            shown = track;
            Chosen = null;
            ViewFixed = false;
            Selection.Clear();
        }
        Keys = keys;
        Smooth = smooth;
        Length = Math.Max(.01, length);
        if (!dragging) Selection.Keep(keys);        // пока ключи тянут, их время в выделении ещё прежнее
        if (Chosen is { } chosen && Find(chosen) < 0) Chosen = null;
        if (!ViewFixed && !dragging) Fit();
    }

    /// <summary>Номер ключа в этот момент времени; −1 — нет такого.</summary>
    public int Find(double time)
    {
        for (int n = 0; n < Keys.Count; n++)
            if (Math.Abs(Keys[n].Time - time) < 1e-4) return n;
        return -1;
    }

    /// <summary>Составляющие, которые видны и ловят мышь.</summary>
    public List<int> Visible()
    {
        int count = Keys.Count > 0 ? Keys[0].Values.Length : 0;
        return [.. Enumerable.Range(0, count).Where(part => !Hidden.Contains(part))];
    }

    /// <summary>Показать кривую целиком: весь клип по времени, все видимые составляющие по значению.</summary>
    public void Fit()
    {
        Start = 0;
        Span = Length;
        var parts = Visible();
        if (parts.Count == 0) parts = [0];
        var values = new List<double>();
        foreach (var key in Keys)
            values.AddRange(parts.Where(p => p < key.Values.Length).Select(p => key.Values[p]));
        for (int n = 0; n < Keys.Count - 1; n++)
            for (int s = 0; s <= 8; s++)
            {
                var between = ClipCurves.Curve(Keys, n, Between(n, s / 8.0), Smooth);
                values.AddRange(parts.Where(p => p < between.Length).Select(p => between[p]));
            }
        double low = values.Count > 0 ? values.Min() : -1;
        double high = values.Count > 0 ? values.Max() : 1;
        double room = Math.Max((high - low) * .15, .1);
        Low = low - room;
        High = high + room;
    }

    /// <summary>Момент между ключами n и n + 1: part 0 — на первом, 1 — на втором.</summary>
    public double Between(int n, double part) => Keys[n].Time + (Keys[n + 1].Time - Keys[n].Time) * part;

    // --- место <-> время и значение -------------------------------------------------------------------

    private float Room => Math.Max(1, Width - Left - 2 * Edge);

    private float Tall => Math.Max(1, Height - Top - 8);

    public float XOf(double time) => (float)(Left + Edge + (time - Start) / Span * Room);

    public double TimeAt(float x) => Math.Clamp(Start + (x - Left - Edge) / Room * Span, 0, Length);

    public float YOf(double value) => (float)(Top + (High - value) / (High - Low) * Tall);

    public double ValueAt(float y) => High - (y - Top) / Tall * (High - Low);

    /// <summary>Точек экрана на секунду и на единицу значения.</summary>
    public (double X, double Y) Scale() => (Room / Span, Tall / (High - Low));

    /// <summary>Колесо с Ctrl: время крупнее или мельче вокруг этого места.</summary>
    public void ZoomTime(float around, double k)
    {
        double middle = Start + (around - Left - Edge) / Room * Span;
        double old = Span;
        Span = Math.Clamp(old * k, Length / 200, Length);
        Start = Math.Min(Math.Max(0, middle - (middle - Start) * Span / old), Length - Span);
    }

    /// <summary>Колесо: значения крупнее или мельче вокруг этого места.</summary>
    public void ZoomValue(float around, double k)
    {
        double middle = ValueAt(around);
        Low = middle + (Low - middle) * k;
        High = middle + (High - middle) * k;
    }

    /// <summary>Средняя кнопка: вид едет за мышью (start, low, high — каким он был в начале).</summary>
    public void Pan(double start, double low, double high, float shiftX, float shiftY)
    {
        Start = Math.Min(Math.Max(0, start - shiftX / Room * Span), Length - Span);
        double moved = shiftY / Tall * (high - low);
        Low = low + moved;
        High = high + moved;
    }

    /// <summary>Где на экране составляющая part ключа n.</summary>
    public Vector2 Point(int n, int part) => new(XOf(Keys[n].Time), YOf(Keys[n].Values[part]));

    /// <summary>Конец ручки ключа: side −1 — слева, 1 — справа.</summary>
    public Vector2 ArmEnd(int n, int part, int side)
    {
        var (sx, sy) = Scale();
        var slopes = ClipCurves.Slopes(Keys, n);
        double slope = (side < 0 ? slopes.In : slopes.Out)[part];
        var way = new Vector2((float)sx, (float)(-slope * sy));
        float length = Math.Max(1e-6f, way.Length());
        return Point(n, part) + way * (side * Arm / length);
    }
}
