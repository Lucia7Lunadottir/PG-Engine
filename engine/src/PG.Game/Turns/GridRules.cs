using System.Numerics;
using PG.Core;

namespace PG;

/// <summary>
/// Клетка дороже обычной: болото, снег, лес (её 11.12, пошаговка дальше). Шаг В эту клетку стоит Cost шагов;
/// путь обходит её, если в обход дешевле. Объект занимает клетку, в которой стоит.
/// </summary>
[AddComponentMenu("turns")]
public struct GridCost : IComponent
{
    [Default(2f)]
    [Min(0.01f)]
    [Max(1000f)]
    [Tooltip("сколько шагов стоит войти в эту клетку: болото, снег; путь обходит её, если в обход дешевле")]
    public float Cost;

    internal static GridCost Read(ComponentReader c) => new() { Cost = Math.Max(.01f, c.Float("Cost", 2)) };
}

/// <summary>Цена клеток, линия видимости и дальность. Пути — в GridPaths.cs, сама сетка — в Grid.cs.</summary>
public static partial class Grid
{
    /// <summary>Сколько стоит шаг в клетку: 1, у клеток с GridCost — их цена.</summary>
    public static Dictionary<Cell, float> Costs()
    {
        var costs = new Dictionary<Cell, float>();
        if (World.Current is not { } world) return costs;
        foreach (var e in world.Store.Query<Transform, GridCost>().Entities)
        {
            var cell = CellOf(e.GetComponent<Transform>().Position);
            costs[cell] = Math.Max(costs.GetValueOrDefault(cell, 1), e.GetComponent<GridCost>().Cost);
        }
        return costs;
    }

    /// <summary>Клетки, сквозь которые не видно: GridBlocker без SeeThrough (стена — да, низкий забор — нет).</summary>
    public static HashSet<Cell> SightBlocked()
    {
        var blocked = new HashSet<Cell>();
        if (World.Current is not { } world) return blocked;
        foreach (var e in world.Store.Query<Transform, GridBlocker>().Entities)
            if (!e.GetComponent<GridBlocker>().SeeThrough)
                blocked.Add(CellOf(e.GetComponent<Transform>().Position));
        return blocked;
    }

    /// <summary>Клетки на прямой от a до b, обе включительно. У шестиугольников — по кубическим координатам.</summary>
    public static List<Cell> Line(Cell a, Cell b)
    {
        int n = Distance(a, b);
        var line = new List<Cell>(n + 1);
        var (m, _) = Current();
        for (int i = 0; i <= n; i++)
        {
            float k = n == 0 ? 0 : (float)i / n;
            // чуть в сторону, чтобы прямая точно по углу клеток выбирала одну и ту же сторону
            var cell = m.Shape == GridShape.Hex ? HexLerp(a, b, k) : new Cell((int)MathF.Round(a.X + (b.X - a.X) * k + 1e-4f), (int)MathF.Round(a.Y + (b.Y - a.Y) * k + 1e-4f));
            if (line.Count == 0 || line[^1] != cell) line.Add(cell);
        }
        return line;
    }

    private static Cell HexLerp(Cell a, Cell b, float k)
    {
        static Vector3 Cube(Cell c)
        {
            float x = c.X - (c.Y - (c.Y & 1)) / 2f;
            return new Vector3(x, -x - c.Y, c.Y);
        }
        var p = Vector3.Lerp(Cube(a), Cube(b), k) + new Vector3(1e-4f, 2e-4f, -3e-4f);
        var r = new Vector3(MathF.Round(p.X), MathF.Round(p.Y), MathF.Round(p.Z));
        var d = Vector3.Abs(r - p);
        if (d.X > d.Y && d.X > d.Z) r.X = -r.Y - r.Z;
        else if (d.Y <= d.Z) r.Z = -r.X - r.Y;
        int row = (int)r.Z;
        return new Cell((int)r.X + (row - (row & 1)) / 2, row);
    }

    /// <summary>Видно ли из клетки a клетку b: между ними нет стены (сами a и b не считаются).</summary>
    public static bool CanSee(Cell a, Cell b, HashSet<Cell>? blocked = null)
    {
        blocked ??= SightBlocked();
        var line = Line(a, b);
        for (int i = 1; i < line.Count - 1; i++)
            if (blocked.Contains(line[i])) return false;
        return true;
    }

    /// <summary>Можно ли достать: не дальше range клеток и видно (атака лучника, заклинание).</summary>
    public static bool InRange(Cell a, Cell b, int range) => Distance(a, b) <= range && CanSee(a, b);

    /// <summary>Клетки, которые видно из from не дальше radius — для тумана войны (что видит команда — их объединение).</summary>
    public static Cell[] Visible(Cell from, int radius)
    {
        var (m, _) = Current();
        var blocked = SightBlocked();
        var seen = new List<Cell>();
        for (int y = Math.Max(0, from.Y - radius); y <= Math.Min(m.Height - 1, from.Y + radius); y++)
            for (int x = Math.Max(0, from.X - radius - 1); x <= Math.Min(m.Width - 1, from.X + radius + 1); x++)
                if (new Cell(x, y) is var c && Distance(from, c) <= radius && CanSee(from, c, blocked))
                    seen.Add(c);
        return [.. seen];
    }

    // --- то же точками мира: для «Логики» ------------------------------------------------------------------------

    /// <summary>Видно ли из точки a точку b по клеткам.</summary>
    public static bool CanSeePlace(Vector3 a, Vector3 b) => CanSee(CellOf(a), CellOf(b));

    /// <summary>Достаёт ли из a до b на range клеток (и видно).</summary>
    public static bool InRangePlace(Vector3 a, Vector3 b, float range) => InRange(CellOf(a), CellOf(b), (int)range);

    /// <summary>Середины клеток, которые видно из точки не дальше radius.</summary>
    public static Vector3[] VisiblePlaces(Vector3 from, float radius) => [.. Visible(CellOf(from), (int)radius).Select(Center)];

    /// <summary>Сколько шагов стоит путь (с ценой клеток) — столько и тратить SpendMoves.</summary>
    public static float PathCost(Vector3 from, Vector3 to, ObjectLink who = default)
    {
        var costs = Costs();
        return Path(CellOf(from), CellOf(to), who).Sum(c => costs.GetValueOrDefault(c, 1));
    }
}
