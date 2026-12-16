namespace PG.Core.Terrains;

/// <summary>
/// Соседние ландшафты: края держатся вместе. После мазка общий край двух соседей становится средним их краёв.
/// Соседи — одинакового размера и точности, на одной высоте, вплотную по X или Z. Перенос с Python (core/land/neighbors.py, welded).
/// </summary>
public static class LandWeld
{
    /// <summary>Какую часть размера соседи могут не совпадать.</summary>
    public const float Close = .01f;

    /// <summary>С какой стороны от a стоит b: (1, 0) справа, (-1, 0) слева, (0, 1) дальше, (0, -1) ближе; null — не соседи.</summary>
    public static (int X, int Z)? SideOf(LandGrid a, LandGrid b)
    {
        if (Math.Abs(a.Size - b.Size) > Close * a.Size || a.Cells != b.Cells || Math.Abs(a.CenterY - b.CenterY) > 1e-3) return null;
        double x = (b.CenterX - a.CenterX) / a.Size, z = (b.CenterZ - a.CenterZ) / a.Size;
        var side = ((int)Math.Round(x, MidpointRounding.ToEven), (int)Math.Round(z, MidpointRounding.ToEven));
        bool edge = side is (1, 0) or (-1, 0) or (0, 1) or (0, -1);
        return edge && Math.Abs(x - side.Item1) < Close && Math.Abs(z - side.Item2) < Close ? side : null;
    }

    /// <summary>Номера точек края сетки со стороны side: справа — последний столбец, дальше — последний ряд.</summary>
    private static IEnumerable<int> Edge(LandGrid land, (int X, int Z) side) => side switch
    {
        (1, 0) => Enumerable.Range(0, land.Side).Select(r => r * land.Side + land.Side - 1),
        (-1, 0) => Enumerable.Range(0, land.Side).Select(r => r * land.Side),
        (0, 1) => Enumerable.Range(0, land.Side).Select(c => (land.Side - 1) * land.Side + c),
        _ => Enumerable.Range(0, land.Side),
    };

    /// <summary>
    /// Сшить края изменённых земель changed со всеми соседями из lands. Возвращает, у кого сетка поменялась (и изменённые,
    /// и соседи) — им надо перепаковать Heights.
    /// </summary>
    public static HashSet<string> Weld(IReadOnlyDictionary<string, LandGrid> lands, IEnumerable<string> changed)
    {
        var touched = new HashSet<string>();
        foreach (var id in changed)
            foreach (var (other, land) in lands)
            {
                if (other == id || SideOf(lands[id], land) is not { } side) continue;
                var mine = Edge(lands[id], side).ToArray();
                var yours = Edge(land, (-side.X, -side.Z)).ToArray();
                for (int k = 0; k < mine.Length; k++)
                {
                    float mean = (lands[id].Heights[mine[k]] + land.Heights[yours[k]]) / 2;
                    if (lands[id].Heights[mine[k]] != mean) { lands[id].Heights[mine[k]] = mean; touched.Add(id); }
                    if (land.Heights[yours[k]] != mean) { land.Heights[yours[k]] = mean; touched.Add(other); }
                }
            }
        return touched;
    }
}
