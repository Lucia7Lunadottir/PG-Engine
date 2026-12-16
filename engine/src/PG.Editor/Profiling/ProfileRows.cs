namespace PG.Editor.Profiling;

/// <summary>Строка списка профайлера: часть кадра, её время и строки внутри неё (модели внутри «непрозрачного»).</summary>
public sealed class ProfileRow(string name)
{
    public string Name => name;
    public double Average { get; set; }
    public double Worst { get; set; }
    public List<ProfileRow> Inside { get; } = [];
}

/// <summary>
/// Список частей кадра: самое долгое — сверху. Строки не пропадают: части, которой в новом отчёте нет, ставится ноль —
/// так видно, что система была и перестала работать, и список не прыгает.
/// </summary>
public sealed class ProfileRows
{
    private readonly Dictionary<string, ProfileRow> rows = [];

    /// <summary>Строка части по её имени («gpu/rest», «physics»); null — такой не было.</summary>
    public ProfileRow? Find(string name) => rows.GetValueOrDefault(name);

    /// <summary>Строки верхнего уровня, от долгих к быстрым; внутри каждой — так же.</summary>
    public List<ProfileRow> Top { get; private set; } = [];

    public void Clear()
    {
        rows.Clear();
        Top = [];
    }

    /// <summary>Принять части нового отчёта.</summary>
    public void Show(IReadOnlyDictionary<string, (double Average, double Worst)> parts)
    {
        var all = ProfileMath.WithRest(parts);
        foreach (var row in rows.Values) (row.Average, row.Worst) = (0, 0);
        foreach (var (name, time) in all.OrderBy(p => ProfileMath.Depth(p.Key)))        // сначала «непрозрачное», потом модели внутри него
        {
            if (name == ProfileMath.GpuTotal) continue;                                 // он в заголовке: внутри него вся видеокарта
            var row = Row(name);
            (row.Average, row.Worst) = (time.Average, time.Worst);
        }
        Top = Sorted(rows.Values.Where(r => ProfileMath.Depth(r.Name) <= 1 && !Drawing(r.Name)));
        foreach (var row in rows.Values.Where(r => r.Inside.Count > 1))
        {
            var sorted = Sorted(row.Inside);
            row.Inside.Clear();
            row.Inside.AddRange(sorted);
        }
    }

    private static bool Drawing(string name) => name.StartsWith("draw/", StringComparison.Ordinal);

    private static List<ProfileRow> Sorted(IEnumerable<ProfileRow> some) => [.. some.OrderByDescending(r => Math.Round(r.Average, 2))];

    private ProfileRow Row(string name)
    {
        if (rows.TryGetValue(name, out var known)) return known;
        var row = rows[name] = new ProfileRow(name);
        if (ProfileMath.Depth(name) > 1) Row(name[..name.LastIndexOf('/')]).Inside.Add(row);
        else if (Drawing(name)) Row("draw").Inside.Add(row);                                     // «draw/…»: внутри «Рисование: процессор»       // «gpu/opaque/Pine»: внутри строки «непрозрачное»
        return row;
    }
}
