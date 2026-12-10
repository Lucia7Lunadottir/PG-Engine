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
        var found = new (Probe Light, bool Inside, Vector3 Plus, Vector3 Minus)?[c.Count];
        Parallel.For(0, c.Count, slot =>
        {
            var (cx, cy, cz) = CellOf(c, slot);
            if (!known.TryGetValue((layer, cx, cy, cz), out var at)) return;
            var free = at.Batch.Free.Length > at.Row ? at.Batch.Free[at.Row] : (new Vector3(1e3f), new Vector3(1e3f));
            found[slot] = (solver.Point(at.Batch, at.Row), at.Batch.Inside[at.Row], free.Item1, free.Item2);
            float key = at.Batch.Inside[at.Row] ? .25f : 999 + Math.Min(at.Batch.Open[at.Row], .998f) * .5f;
            rows[slot * 4 + 3] = new Vector4(cx, cy, cz, key);
            if (at.Batch.Free.Length > at.Row) (seen[slot * 2], seen[slot * 2 + 1]) = (new Vector4(free.Item1, 1), new Vector4(free.Item2, 1));
        });
        Parallel.For(0, c.Count, slot =>
        {
            if (found[slot] is not { } me) return;
            var p = me.Inside ? me.Light : Smooth(c, found, slot, me.Light, me.Plus, me.Minus);
            (rows[slot * 4], rows[slot * 4 + 1], rows[slot * 4 + 2]) = (p.R, p.G, p.B);
        });
        return rows;
    }

    /// <summary>
    /// Шумоподавление (её вопрос 10.12: «почему у ряби нет размытия, Denoiser?»): свет точки — вместе с шестью соседями,
    /// но только теми, кого точка видит (до стены по этой оси дальше шага) и кто не внутри стены. Сквозь стену не размывает.
    /// </summary>
    private static Probe Smooth(Cascade c, (Probe Light, bool Inside, Vector3 Plus, Vector3 Minus)?[] found, int slot, Probe mine, Vector3 plus, Vector3 minus)
    {
        const float Self = 2;
        var (r, g, b, weight) = (mine.R * Self, mine.G * Self, mine.B * Self, Self);
        var (cx, cy, cz) = CellOf(c, slot);
        for (int axis = 0; axis < 3; axis++)
            foreach (int sign in (int[])[-1, 1])
            {
                float room = sign > 0 ? plus[axis] : minus[axis];
                if (room < c.Step * .95f) continue;                  // стена ближе соседа
                var (nx, ny, nz) = (cx + (axis == 0 ? sign : 0), cy + (axis == 1 ? sign : 0), cz + (axis == 2 ? sign : 0));
                if (nx < c.FirstX || ny < c.FirstY || nz < c.FirstZ || nx >= c.FirstX + c.X || ny >= c.FirstY + c.Y || nz >= c.FirstZ + c.Z) continue;
                if (found[Mod(nx, c.X) + c.X * (Mod(ny, c.Y) + c.Y * Mod(nz, c.Z))] is not { Inside: false } other) continue;
                (r, g, b, weight) = (r + other.Light.R, g + other.Light.G, b + other.Light.B, weight + 1);
            }
        return new Probe(r / weight, g / weight, b / weight);
    }

    private static (int X, int Y, int Z) CellOf(Cascade c, int slot)
    {
        int tx = slot % c.X, ty = slot / c.X % c.Y, tz = slot / c.X / c.Y;
        return (c.FirstX + Mod(tx - c.FirstX, c.X), c.FirstY + Mod(ty - c.FirstY, c.Y), c.FirstZ + Mod(tz - c.FirstZ, c.Z));
    }

    private static int Mod(int a, int n) => (a % n + n) % n;
}
