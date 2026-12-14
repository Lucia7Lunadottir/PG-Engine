using System.Numerics;
using PG.Core;

namespace PG;

/// <summary>Клетка сетки: столбец X и ряд Y. (0, 0) — у объекта с GridMap.</summary>
public readonly record struct Cell(int X, int Y);

public enum GridShape { Square, Hex }

/// <summary>
/// Сетка для пошаговой игры (её 11.12: «жене нужна помощь для пошаговки»). Лежит на объекте: его место — угол клетки (0, 0),
/// X идёт вдоль мировой X, Y — вдоль Z. Hex — шестиугольники «остриём вверх», нечётные ряды сдвинуты на полклетки.
/// Кто занимает клетку — объекты с TurnUnit и GridBlocker. Всё остальное — <see cref="Grid"/>.
/// </summary>
[AddComponentMenu("turns")]
public struct GridMap : IComponent
{
    [Default(1f)]
    [Min(0.01f)]
    [Max(1000f)]
    public float CellSize;
    [Default(10)]
    [Min(1f)]
    [Max(10000f)]
    public int Width;

    [Default(10)]
    [Min(1f)]
    [Max(10000f)]
    public int Height;
    public GridShape Shape;
    /// <summary>У квадратов: ходить и наискосок.</summary>
    [ShowIf("Shape", "Square")]
    [Tooltip("ходить и наискосок")]
    public bool Diagonal;
    /// <summary>Чем подсвечивать клетки (Grid.Show): плоская модель .glb размером в клетку; пусто — встроенный квадрат.</summary>
    [Tooltip("чем подсвечивать клетки (Grid.Show): плоская модель размером в клетку")]
    public ModelLink Marker;

    [Tooltip("цвет подсветки клеток; без Marker — встроенный квадрат")]
    public MaterialAssetLink MarkerMaterial;
    /// <summary>Чем накрывать клетки в тумане войны (Grid.ShowFog): тёмный полупрозрачный материал.</summary>
    [Tooltip("чем накрыт туман войны (Grid.ShowFog): тёмный полупрозрачный материал")]
    public MaterialAssetLink FogMaterial;

    internal static GridMap Read(ComponentReader c) => new()
    {
        CellSize = Math.Max(.01f, c.Float("CellSize", 1)),
        Width = Math.Max(1, (int)c.Float("Width", 10)),
        Height = Math.Max(1, (int)c.Float("Height", 10)),
        Shape = c.Enum("Shape", GridShape.Square),
        Diagonal = c.Bool("Diagonal", false),
        Marker = new ModelLink(c.Text("Marker", "")),
        MarkerMaterial = new MaterialAssetLink(c.Text("MarkerMaterial", "")),
        FogMaterial = new MaterialAssetLink(c.Text("FogMaterial", "")),
    };
}

/// <summary>Клетку не пройти: стена, камень, дерево. Объект занимает клетку, в которой стоит. SeeThrough — сквозь неё
/// видно и можно стрелять (низкий забор, вода); без него она закрывает линию видимости (Grid.CanSee).</summary>
[AddComponentMenu("turns")]
public struct GridBlocker : IComponent
{
    [Tooltip("сквозь неё видно и можно стрелять (низкий забор, вода); без галочки она закрывает линию видимости")]
    public bool SeeThrough;

    internal static GridBlocker Read(ComponentReader c) => new() { SeeThrough = c.Bool("SeeThrough", false) };
}

/// <summary>
/// Сетка пошаговой игры из кода и «Логики»: <c>Grid.CellOf(pos)</c>, <c>Grid.Path(from, to)</c>, <c>Grid.Reachable(from, 4)</c>.
/// Нет объекта с GridMap — клетки по метру, путь пустой.
/// </summary>
public static partial class Grid
{
    private static readonly Cell[] SquareSteps = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1)];
    private static readonly Cell[] DiagonalSteps = [new(1, 1), new(1, -1), new(-1, 1), new(-1, -1)];
    private static readonly Cell[] EvenRow = [new(1, 0), new(-1, 0), new(0, -1), new(-1, -1), new(0, 1), new(-1, 1)];
    private static readonly Cell[] OddRow = [new(1, 0), new(-1, 0), new(1, -1), new(0, -1), new(1, 1), new(0, 1)];

    internal static (GridMap Map, Vector3 Origin) Current()
    {
        if (World.Current is { } world)
            foreach (var e in world.Store.Query<GridMap>().Entities)
                return (e.GetComponent<GridMap>(), e.HasComponent<Transform>() ? e.GetComponent<Transform>().Position : Vector3.Zero);
        return (new GridMap { CellSize = 1, Width = 1000, Height = 1000 }, Vector3.Zero);
    }

    private static float RowStep(GridMap m) => m.Shape == GridShape.Hex ? m.CellSize * .8660254f : m.CellSize;

    /// <summary>В какой клетке точка мира.</summary>
    public static Cell CellOf(Vector3 place)
    {
        var (m, o) = Current();
        int y = (int)MathF.Round((place.Z - o.Z) / RowStep(m) - .5f);
        float shift = m.Shape == GridShape.Hex && (y & 1) == 1 ? .5f : 0;
        return new((int)MathF.Round((place.X - o.X) / m.CellSize - .5f - shift), y);
    }

    /// <summary>Середина клетки в мире (на высоте объекта с сеткой).</summary>
    public static Vector3 Center(Cell c)
    {
        var (m, o) = Current();
        float shift = m.Shape == GridShape.Hex && (c.Y & 1) == 1 ? .5f : 0;
        return o + new Vector3((c.X + .5f + shift) * m.CellSize, 0, (c.Y + .5f) * RowStep(m));
    }

    public static bool Inside(Cell c)
    {
        var (m, _) = Current();
        return c.X >= 0 && c.Y >= 0 && c.X < m.Width && c.Y < m.Height;
    }

    /// <summary>Соседние клетки внутри сетки.</summary>
    public static IEnumerable<Cell> Neighbors(Cell c)
    {
        var (m, _) = Current();
        var steps = m.Shape == GridShape.Hex ? ((c.Y & 1) == 1 ? OddRow : EvenRow) : m.Diagonal ? [.. SquareSteps, .. DiagonalSteps] : SquareSteps;
        foreach (var s in steps)
            if (new Cell(c.X + s.X, c.Y + s.Y) is var n && Inside(n)) yield return n;
    }

    /// <summary>Сколько шагов между клетками, если ничего не мешает.</summary>
    public static int Distance(Cell a, Cell b)
    {
        var (m, _) = Current();
        if (m.Shape == GridShape.Hex)
        {
            var (ax, az) = (a.X - (a.Y - (a.Y & 1)) / 2, a.Y);
            var (bx, bz) = (b.X - (b.Y - (b.Y & 1)) / 2, b.Y);
            int dx = ax - bx, dz = az - bz;
            return (Math.Abs(dx) + Math.Abs(dz) + Math.Abs(dx + dz)) / 2;
        }
        int x = Math.Abs(a.X - b.X), y = Math.Abs(a.Y - b.Y);
        return m.Diagonal ? Math.Max(x, y) : x + y;
    }

    /// <summary>Клетки, которые сейчас заняты: GridBlocker и TurnUnit. except — этот объект не считать (тот, кто ходит).</summary>
    public static HashSet<Cell> Taken(ObjectLink except = default)
    {
        var taken = new HashSet<Cell>();
        if (World.Current is not { } world) return taken;
        foreach (var e in world.Store.Query<Transform, GridBlocker>().Entities)
            taken.Add(CellOf(e.GetComponent<Transform>().Position));
        foreach (var e in world.Store.Query<Transform, TurnUnit>().Entities)
            if (e != except.Entity) taken.Add(CellOf(e.GetComponent<Transform>().Position));
        return taken;
    }
}
