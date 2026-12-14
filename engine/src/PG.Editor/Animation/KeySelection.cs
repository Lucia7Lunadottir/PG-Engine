namespace PG.Editor.Animation;

/// <summary>
/// Выделенные ключи кривых: пары (время ключа, составляющая — 0 X, 1 Y, 2 Z). Время округлено: ключ ищется по нему.
/// </summary>
public sealed class KeySelection
{
    private HashSet<(double Time, int Part)> points = [];

    private static double Rounded(double time) => Math.Round(time, 4);

    private static bool Same(double a, double b) => Math.Abs(a - b) < 1e-4;

    /// <summary>Есть ли выделенные.</summary>
    public bool Any => points.Count > 0;

    public void Clear() => points = [];

    /// <summary>Выделить только этот.</summary>
    public void Only(double time, int part) => points = [(Rounded(time), part)];

    public void Add(double time, int part) => points.Add((Rounded(time), part));

    /// <summary>Shift-щелчок: выделен — снять, не выделен — добавить.</summary>
    public void Toggle(double time, int part)
    {
        var point = (Rounded(time), part);
        if (!points.Remove(point)) points.Add(point);
    }

    public bool Has(double time, int part) => points.Contains((Rounded(time), part));

    /// <summary>Выделена ли хоть одна составляющая ключа в этот момент.</summary>
    public bool HasKey(double time) => points.Any(p => Same(p.Time, time));

    /// <summary>Выделенные ключи по времени, без повторов.</summary>
    public List<double> Times() => [.. points.Select(p => p.Time).Distinct().Order()];

    /// <summary>Какие составляющие ключа выделены.</summary>
    public HashSet<int> PartsAt(double time) => [.. points.Where(p => Same(p.Time, time)).Select(p => p.Part)];

    /// <summary>Ключи переехали: старое время → новое.</summary>
    public void Moved(IReadOnlyDictionary<double, double> mapping) =>
        points = [.. points.Select(p => (Rounded(mapping.TryGetValue(p.Time, out var now) ? now : p.Time), p.Part))];

    /// <summary>Ключей, которых больше нет, не держать.</summary>
    public void Keep(IReadOnlyList<CurveKey> keys) => points = [.. points.Where(p => keys.Any(k => Same(k.Time, p.Time)))];
}
