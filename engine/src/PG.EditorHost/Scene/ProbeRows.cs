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

    /// <summary>Клетки слоёв, которых ещё нет, — ближние к камере первыми, порциями по portion; слои мельче from — пропустить.</summary>
    public IEnumerable<List<Cell>> Missing(Cascade[] plan, Vector3 eye, int portion, int from = 0)
    {
        var all = new List<Cell>();
        for (int layer = from; layer < plan.Length; layer++)
        {
            var c = plan[layer];
            for (int z = 0; z < c.Z; z++)
                for (int y = 0; y < c.Y; y++)
                    for (int x = 0; x < c.X; x++)
                    {
                        var (cx, cy, cz) = (c.FirstX + x, c.FirstY + y, c.FirstZ + z);
                        if (!known.ContainsKey((layer, cx, cy, cz)))
                            all.Add(new Cell(layer, cx, cy, cz, c.Origin + new Vector3(cx, cy, cz) * c.Step));
                    }
        }
        all.Sort((a, b) => Vector3.DistanceSquared(a.Place, eye).CompareTo(Vector3.DistanceSquared(b.Place, eye)));
        for (int i = 0; i < all.Count; i += portion)
            yield return all.GetRange(i, Math.Min(portion, all.Count - i));
    }

    public void Add(List<Cell> cells, ClusterLinks batch)
    {
        for (int i = 0; i < cells.Count; i++)
            known[(cells[i].Layer, cells[i].X, cells[i].Y, cells[i].Z)] = (batch, i);
        if (Recording)
            lock (recorded) recorded.Add(new PointCache.Batch([.. cells.Select(c => (c.Layer, c.X, c.Y, c.Z))], [.. cells.Select(c => c.Place)], batch));
    }

    /// <summary>Запоминать порции для диска (<see cref="PointCache"/>): только первые точки запуска, у места старта.</summary>
    public bool Recording { get; set; }

    private readonly List<PointCache.Batch> recorded = [];

    /// <summary>Посчитанные с начала записи порции — вместе с теми, что пришли с диска.</summary>
    public List<PointCache.Batch> Recorded()
    {
        lock (recorded) return [.. recorded];
    }

    /// <summary>Точки с диска: те же клетки и строки, считать их лучами не нужно. Возвращает, сколько точек.</summary>
    public int Restore(List<PointCache.Batch> batches)
    {
        foreach (var b in batches)
        {
            for (int i = 0; i < b.Cells.Length; i++) known[b.Cells[i]] = (b.Links, i);
            if (Recording) lock (recorded) recorded.Add(b);
        }
        return batches.Sum(b => b.Cells.Length);
    }

    /// <summary>
    /// Строки слоя для видеокарты, в порядке его памяти (по кругу, как у Plasma): свет, а в четвёртой строке — клетка и «готовность»:
    /// 999 и доля неба в дробной части; внутри стены — 0.25; ещё не посчитана — 0, и шейдер её не берёт.
    /// </summary>
    public Vector4[] Rows(ClusterSolver solver, Cascade c, int layer) => Rows(solver, c, layer, out _);

    /// <summary>
    /// Откуда брать массивы строк: их пишут заново на каждый пересчёт света, а размер слоя тот же. Ставит ClusterLight —
    /// запас того, кто строки потом отправит видеокарте и вернёт (ProbeLight.Spare). Не задан — массивы каждый раз новые.
    /// </summary>
    public ArrayStock<Vector4>? Stock { get; set; }

    private Vector4[] Blank(int length) => Stock?.Take(length) ?? new Vector4[length];

    /// <summary>Шумоподавитель: проходов и вес самой точки (ProbeDenoise.SelfWeight). Ставит ClusterLight из настроек Light Probes.</summary>
    public (int Passes, float Self) Denoise { get; set; } = (2, 2);

    /// <summary>sight — по две строки на точку: свободно до стены по +X+Y+Z и по −X−Y−Z, в четвёртом числе 1 — «известно».</summary>
    public Vector4[] Rows(ClusterSolver solver, Cascade c, int layer, out Vector4[] sight)
    {
        var rows = Blank(c.Count * ProbeLight.RowsPerProbe);
        var seen = sight = Blank(c.Count * ProbeLight.SightPerProbe);
        var (found, spare) = Drafts(layer, c.Count);
        Parallel.For(0, c.Count, Threads, slot =>
        {
            found[slot] = null;
            var (cx, cy, cz) = CellOf(c, slot);
            if (!known.TryGetValue((layer, cx, cy, cz), out var at)) return;
            var free = at.Batch.Free.Length > at.Row ? at.Batch.Free[at.Row] : (new Vector3(1e3f), new Vector3(1e3f));
            found[slot] = (solver.Point(at.Batch, at.Row), at.Batch.Inside[at.Row], free.Item1, free.Item2);
            float key = at.Batch.Inside[at.Row] ? .25f : 999 + Math.Min(at.Batch.Open[at.Row], .998f) * .5f;
            rows[slot * 4 + 3] = new Vector4(cx, cy, cz, key);
            if (at.Batch.Free.Length > at.Row)
                (seen[slot * 2], seen[slot * 2 + 1]) = (new Vector4(free.Item1, 1), new Vector4(free.Item2, 1));
        });
        for (int pass = 0; pass < Denoise.Passes; pass++)          // шумоподавитель: два прохода — пятна у прожектора уходят (её 10.12)
        {
            var (now, next) = (found, spare);
            Parallel.For(0, c.Count, Threads, slot => next[slot] = now[slot] is { } me ? me with { Light = me.Inside ? me.Light : Smooth(c, now, slot, me.Light, me.Plus, me.Minus, Denoise.Self) } : null);
            (found, spare) = (next, now);
        }
        for (int slot = 0; slot < c.Count; slot++)
            if (found[slot] is { } p)
                (rows[slot * 4], rows[slot * 4 + 1], rows[slot * 4 + 2]) = (p.Light.R, p.Light.G, p.Light.B);
        return rows;
    }

    /// <summary>Половина мощности — игре: свет может подождать, кадр — нет.</summary>
    internal static readonly ParallelOptions Threads = PG.Core.BackgroundWork.Options(Math.Max(1, Environment.ProcessorCount / 4));

    private readonly Dictionary<int, ((Probe, bool, Vector3, Vector3)?[], (Probe, bool, Vector3, Vector3)?[])> drafts = [];

    /// <summary>Черновики слоя: одни и те же, иначе в полёте — десятки мегабайт мусора на каждый пересчёт. Пересчёт всегда один.</summary>
    private ((Probe Light, bool Inside, Vector3 Plus, Vector3 Minus)?[], (Probe Light, bool Inside, Vector3 Plus, Vector3 Minus)?[]) Drafts(int layer, int count)
    {
        if (!drafts.TryGetValue(layer, out var made) || made.Item1.Length != count)
            drafts[layer] = made = (new (Probe, bool, Vector3, Vector3)?[count], new (Probe, bool, Vector3, Vector3)?[count]);
        return made;
    }

    private const int Remember = 4;         // во сколько раз больше клеток, чем в слоях, помним: вернулась камера — свет уже готов

    /// <summary>Забыть клетки, от которых камера далеко улетела: иначе память растёт, пока летишь.</summary>
    public void Forget(Cascade[] plan)
    {
        if (known.Count <= plan.Sum(c => c.Count) * Remember) return;
        foreach (var (layer, x, y, z) in known.Keys)
        {
            if (layer < plan.Length && Near(x, plan[layer].FirstX, plan[layer].X) && Near(y, plan[layer].FirstY, plan[layer].Y) && Near(z, plan[layer].FirstZ, plan[layer].Z))
                continue;
            known.TryRemove((layer, x, y, z), out _);
        }
    }

    private static bool Near(int at, int first, int count) => at >= first - count / 4 && at < first + count + count / 4;

    /// <summary>Шумоподавитель (её вопрос 10.12: «почему у ряби нет размытия?») — общий с запеканием: <see cref="ProbeDenoise"/>.</summary>
    private static Probe Smooth(Cascade c, (Probe Light, bool Inside, Vector3 Plus, Vector3 Minus)?[] found, int slot, Probe mine, Vector3 plus, Vector3 minus, float self)
    {
        var (cx, cy, cz) = CellOf(c, slot);
        return ProbeDenoise.Mix(mine, (plus, minus), c.Step, self, new Beside(c, found, cx, cy, cz));
    }

    /// <summary>Соседи клетки (x, y, z) слоя: структурой, а не функцией, — без мусора на каждую точку.</summary>
    private readonly struct Beside(Cascade c, (Probe Light, bool Inside, Vector3 Plus, Vector3 Minus)?[] found, int x, int y, int z) : ProbeDenoise.INeighbours
    {
        public Probe? At(int axis, int sign)
        {
            int nx = x + (axis == 0 ? sign : 0);
            int ny = y + (axis == 1 ? sign : 0);
            int nz = z + (axis == 2 ? sign : 0);
            if (nx < c.FirstX || ny < c.FirstY || nz < c.FirstZ || nx >= c.FirstX + c.X || ny >= c.FirstY + c.Y || nz >= c.FirstZ + c.Z)
                return null;                // сосед за краем слоя
            return found[Mod(nx, c.X) + c.X * (Mod(ny, c.Y) + c.Y * Mod(nz, c.Z))] is { Inside: false } other ? other.Light : null;
        }
    }

    private static (int X, int Y, int Z) CellOf(Cascade c, int slot)
    {
        int tx = slot % c.X, ty = slot / c.X % c.Y, tz = slot / c.X / c.Y;
        return (c.FirstX + Mod(tx - c.FirstX, c.X), c.FirstY + Mod(ty - c.FirstY, c.Y), c.FirstZ + Mod(tz - c.FirstZ, c.Z));
    }

    private static int Mod(int a, int n) => (a % n + n) % n;
}
