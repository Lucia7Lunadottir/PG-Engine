namespace PG.Editor.Animation;

/// <summary>
/// Перенос выделенных ключей мышью, всех разом. Считается от того, как ключи стояли в начале, — поэтому дрожь мыши
/// не копит ошибку. Невыделенных соседей ключи не перепрыгивают и из клипа не выходят.
/// </summary>
public sealed class GroupMove
{
    /// <summary>Ключи ближе этого — один и тот же (как в клипе).</summary>
    public const double Same = 1.0 / 60;

    private readonly CurveSpace space;
    private readonly Dictionary<double, CurveKey> start = [];
    private readonly double left;
    private readonly double right;

    /// <summary>Где каждый перенесённый ключ сейчас: время в начале → время теперь.</summary>
    public Dictionary<double, double> Now { get; } = [];

    public GroupMove(CurveSpace space)
    {
        this.space = space;
        foreach (double time in space.Selection.Times())
        {
            int n = space.Find(time);
            if (n < 0) continue;
            start[time] = space.Keys[n];
            Now[time] = time;
        }
        var others = space.Keys.Where(k => !space.Selection.HasKey(k.Time)).Select(k => k.Time).ToList();
        double room = Same * 1.5;
        // сколько можно уехать влево и вправо, не наехав на невыделенный ключ и не выйдя из клипа
        left = start.Keys.Select(t => t - others.Where(o => o < t).DefaultIfEmpty(-room).Max() - room).DefaultIfEmpty(0).Min();
        right = start.Keys.Select(t => others.Where(o => o > t).DefaultIfEmpty(space.Length + room).Min() - room - t).DefaultIfEmpty(0).Min();
    }

    /// <summary>
    /// Сдвинуть на dt секунд и dv единиц от начала. Возвращает правки для редактора по порядку:
    /// [время ключа сейчас, новое время, новое значение].
    /// </summary>
    public List<object?[]> To(double dt, double dv)
    {
        dt = Math.Clamp(dt, -left, right);
        var order = dt > 0 ? start.Keys.OrderDescending() : start.Keys.Order();       // вправо — с последнего, чтобы ключи не сливались по дороге
        var moves = new List<object?[]>();
        foreach (double time in order)
        {
            var key = start[time];
            double moved = Math.Round(time + dt, 4);
            moves.Add([Now[time], moved, Value(key, space.Selection.PartsAt(time), dv)]);
            Now[time] = moved;
        }
        return moves;
    }

    /// <summary>Новое значение ключа: выделенные составляющие сдвинуты на dv; текст двигается только по времени.</summary>
    private static object? Value(CurveKey key, HashSet<int> parts, double dv)
    {
        if (key.Text) return key.Raw.GetString();
        var values = (double[])key.Values.Clone();
        foreach (int part in parts.Where(p => p < values.Length)) values[part] = Math.Round(values[part] + dv, 4);
        return key.Many ? values : values[0];
    }
}
