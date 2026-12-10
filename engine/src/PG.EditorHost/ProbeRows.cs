using System.Collections.Concurrent;
using PG.Core.Baking;
using PG.Rendering;
using Vector3 = System.Numerics.Vector3;
using Vector4 = System.Numerics.Vector4;

namespace PG.EditorHost;

/// <summary>
/// Строки таблицы «какие кластеры видит точка сетки» — по клеткам решётки каждого слоя. Слой поехал за камерой: прежние клетки
/// остаются посчитанными, новые досчитываются. Строки складываются в стороне, а читаются при пересчёте света — тоже в стороне.
/// </summary>
public sealed class ProbeRows
{
    public readonly record struct Cell(int Layer, int X, int Y, int Z, Vector3 Place);

    private readonly ConcurrentDictionary<(int, int, int, int), (ClusterLinks Batch, int Row)> known = new();

    public void Clear() => known.Clear();

    /// <summary>Клетки слоёв, которых ещё нет, — ближние к камере первыми, порциями по portion.</summary>
    public IEnumerable<List<Cell>> Missing(Cascade[] plan, Vector3 eye, int portion)
    {
        var all = new List<Cell>();
        for (int layer = 0; layer < plan.Length; layer++)
        {
            var c = plan[layer];
            for (int z = 0; z < c.Z; z++)
                for (int y = 0; y < c.Y; y++)
                    for (int x = 0; x < c.X; x++)
                    {
                        var (cx, cy, cz) = (c.FirstX + x, c.FirstY + y, c.FirstZ + z);
                        if (!known.ContainsKey((layer, cx, cy, cz))) all.Add(new Cell(layer, cx, cy, cz, c.Origin + new Vector3(cx, cy, cz) * c.Step));
                    }
        }
        all.Sort((a, b) => Vector3.DistanceSquared(a.Place, eye).CompareTo(Vector3.DistanceSquared(b.Place, eye)));
        for (int i = 0; i < all.Count; i += portion) yield return all.GetRange(i, Math.Min(portion, all.Count - i));
    }

    public void Add(List<Cell> cells, ClusterLinks batch)
    {
        for (int i = 0; i < cells.Count; i++) known[(cells[i].Layer, cells[i].X, cells[i].Y, cells[i].Z)] = (batch, i);
    }

    /// <summary>
    /// Строки слоя для видеокарты, в порядке его памяти (по кругу, как у Plasma): свет, а в четвёртой строке — клетка и «готовность»:
    /// 999 и доля неба в дробной части; внутри стены — 0.25; ещё не посчитана — 0, и шейдер её не берёт.
    /// </summary>
    public Vector4[] Rows(ClusterSolver solver, Cascade c, int layer) => Rows(solver, c, layer, out _);

    /// <summary>sight — по две строки на точку: свободно до стены по +X+Y+Z и по −X−Y−Z, в четвёртом числе 1 — «известно».</summary>
    public Vector4[] Rows(ClusterSolver solver, Cascade c, int layer, out Vector4[] sight)
    {
        var rows = new Vector4[c.Count * ProbeLight.RowsPerProbe];
        var seen = sight = new Vector4[c.Count * ProbeLight.SightPerProbe];
        Parallel.For(0, c.Count, slot =>
        {
            int tx = slot % c.X, ty = slot / c.X % c.Y, tz = slot / c.X / c.Y;
            var (cx, cy, cz) = (c.FirstX + Mod(tx - c.FirstX, c.X), c.FirstY + Mod(ty - c.FirstY, c.Y), c.FirstZ + Mod(tz - c.FirstZ, c.Z));
            if (!known.TryGetValue((layer, cx, cy, cz), out var at)) return;
            var p = solver.Point(at.Batch, at.Row);
            float key = at.Batch.Inside[at.Row] ? .25f : 999 + Math.Min(at.Batch.Open[at.Row], .998f) * .5f;
            (rows[slot * 4], rows[slot * 4 + 1], rows[slot * 4 + 2], rows[slot * 4 + 3]) = (p.R, p.G, p.B, new Vector4(cx, cy, cz, key));
            if (at.Batch.Free.Length > at.Row)
                (seen[slot * 2], seen[slot * 2 + 1]) = (new Vector4(at.Batch.Free[at.Row].Plus, 1), new Vector4(at.Batch.Free[at.Row].Minus, 1));
        });
        return rows;
    }

    private static int Mod(int a, int n) => (a % n + n) % n;
}
