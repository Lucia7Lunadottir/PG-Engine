using System.Globalization;
using System.Text;

namespace PG.Core.Tiles;

/// <summary>
/// Клетки Tilemap: какая плитка (номер клетки листа, слева направо, сверху вниз) лежит в клетке (x, y). В файле сцены —
/// строка «x,y,плитка;x,y,плитка;…» в поле Tiles. Её читают вид (TilemapView), физика (BodyReader) и кисть (TileBrushTool).
/// </summary>
public sealed class TileGrid
{
    private readonly Dictionary<(int X, int Y), int> cells = [];

    public int Count => cells.Count;

    public IEnumerable<(int X, int Y, int Tile)> All => cells.Select(c => (c.Key.X, c.Key.Y, c.Value));

    public static TileGrid Read(string text)
    {
        var grid = new TileGrid();
        foreach (var one in text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = one.Split(',');
            if (parts.Length == 3 && int.TryParse(parts[0], CultureInfo.InvariantCulture, out int x) && int.TryParse(parts[1], CultureInfo.InvariantCulture, out int y)
                && int.TryParse(parts[2], CultureInfo.InvariantCulture, out int tile) && tile >= 0)
                grid.cells[(x, y)] = tile;
        }
        return grid;
    }

    /// <summary>По порядку строк и столбцов: одна и та же карта — одна и та же строка.</summary>
    public string Write()
    {
        var text = new StringBuilder();
        foreach (var ((x, y), tile) in cells.OrderBy(c => c.Key.Y).ThenBy(c => c.Key.X))
            text.Append(CultureInfo.InvariantCulture, $"{x},{y},{tile};");
        return text.ToString();
    }

    /// <summary>Положить плитку; true — что-то поменялось.</summary>
    public bool Set(int x, int y, int tile)
    {
        if (cells.TryGetValue((x, y), out int was) && was == tile) return false;
        cells[(x, y)] = tile;
        return true;
    }

    /// <summary>Стереть клетку; true — там что-то было.</summary>
    public bool Clear(int x, int y) => cells.Remove((x, y));

    public int? At(int x, int y) => cells.TryGetValue((x, y), out int tile) ? tile : null;

    /// <summary>Непрерывные ряды занятых клеток по строкам: физике — одна коробка на ряд вместо коробки на клетку.</summary>
    public IEnumerable<(int From, int To, int Y)> Runs()
    {
        foreach (var row in cells.Keys.GroupBy(c => c.Y))
        {
            var xs = row.Select(c => c.X).Order().ToList();
            int start = xs[0], previous = xs[0];
            foreach (int x in xs.Skip(1))
            {
                if (x == previous + 1)
                {
                    previous = x;
                    continue;
                }
                yield return (start, previous, row.Key);
                (start, previous) = (x, x);
            }
            yield return (start, previous, row.Key);
        }
    }
}
