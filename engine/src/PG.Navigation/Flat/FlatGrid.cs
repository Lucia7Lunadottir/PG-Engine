using System.Numerics;

namespace PG.Navigation.Flat;

/// <summary>
/// Сетка 2D-навигации в плоскости XY: какие клетки твёрдые и сколько метров от каждой до ближайшей стены.
/// За краем сетки — стена.
/// </summary>
public sealed class FlatGrid
{
    /// <summary>Больше клеток не бывает: большой мир получает клетки крупнее.</summary>
    public const int MostCells = 4_000_000;

    private const float Diagonal = 1.41421356f;

    private readonly bool[] solid;
    private readonly float[] clearance;

    private FlatGrid(Vector2 origin, float cell, int width, int height)
    {
        (Origin, Cell, Width, Height) = (origin, cell, width, height);
        solid = new bool[width * height];
        clearance = new float[width * height];
    }

    public Vector2 Origin { get; }

    public float Cell { get; }

    public int Width { get; }

    public int Height { get; }

    /// <summary>Сетка по твёрдому; low и high — что ещё должно в неё попасть (пол без стен, места агентов).</summary>
    public static FlatGrid Build(IReadOnlyList<FlatShape> shapes, Vector2 low, Vector2 high, float cell, CancellationToken stop = default)
    {
        foreach (var shape in shapes)
            (low, high) = (Vector2.Min(low, shape.Low), Vector2.Max(high, shape.High));
        var size = Vector2.Max(high - low, new Vector2(cell));
        if (size.X * size.Y / (cell * cell) > MostCells) cell = MathF.Sqrt(size.X * size.Y / MostCells);
        var grid = new FlatGrid(low, cell, (int)MathF.Ceiling(size.X / cell) + 1, (int)MathF.Ceiling(size.Y / cell) + 1);
        foreach (var shape in shapes)
        {
            stop.ThrowIfCancellationRequested();
            grid.Fill(shape);
        }
        grid.Measure();
        return grid;
    }

    public bool Inside(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

    public bool IsSolid(int x, int y) => !Inside(x, y) || solid[y * Width + x];

    /// <summary>Метров от середины клетки до ближайшей стены; у стены — 0.</summary>
    public float Clearance(int x, int y) => Inside(x, y) ? clearance[y * Width + x] : 0;

    public (int X, int Y) CellOf(Vector2 point) => ((int)MathF.Floor((point.X - Origin.X) / Cell), (int)MathF.Floor((point.Y - Origin.Y) / Cell));

    public Vector2 Center(int x, int y) => Origin + new Vector2((x + .5f) * Cell, (y + .5f) * Cell);

    /// <summary>Низ клетки по высоте: здесь стоят ноги того, кто стоит в этой клетке.</summary>
    public float Bottom(int y) => Origin.Y + y * Cell;

    private void Fill(FlatShape shape)
    {
        var (fromX, fromY) = CellOf(shape.Low);
        var (toX, toY) = CellOf(shape.High);
        for (int y = Math.Max(0, fromY); y <= Math.Min(Height - 1, toY); y++)
            for (int x = Math.Max(0, fromX); x <= Math.Min(Width - 1, toX); x++)
                if (!solid[y * Width + x] && shape.Contains(Center(x, y)))
                    solid[y * Width + x] = true;
    }

    /// <summary>Расстояние до стены в два прохода (вперёд и назад, соседи прямо и наискосок); за краем — стена.</summary>
    private void Measure()
    {
        var distance = new float[solid.Length];
        for (int index = 0; index < solid.Length; index++) distance[index] = solid[index] ? 0 : float.MaxValue;
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                ref float here = ref distance[y * Width + x];
                here = Math.Min(here, Math.Min(Near(distance, x - 1, y) + 1, Near(distance, x, y - 1) + 1));
                here = Math.Min(here, Math.Min(Near(distance, x - 1, y - 1) + Diagonal, Near(distance, x + 1, y - 1) + Diagonal));
            }
        for (int y = Height - 1; y >= 0; y--)
            for (int x = Width - 1; x >= 0; x--)
            {
                ref float here = ref distance[y * Width + x];
                here = Math.Min(here, Math.Min(Near(distance, x + 1, y) + 1, Near(distance, x, y + 1) + 1));
                here = Math.Min(here, Math.Min(Near(distance, x + 1, y + 1) + Diagonal, Near(distance, x - 1, y + 1) + Diagonal));
            }
        for (int index = 0; index < solid.Length; index++) clearance[index] = Math.Max(0, distance[index] - .5f) * Cell;
    }

    private float Near(float[] distance, int x, int y) => Inside(x, y) ? distance[y * Width + x] : 0;
}
