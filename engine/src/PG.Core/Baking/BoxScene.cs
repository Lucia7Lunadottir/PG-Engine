namespace PG.Core.Baking;

/// <summary>
/// Цветные кубики, разложенные для видеокарты. Занятые кубики пронумерованы подряд: у каждого места в сетке — номер (0 — пусто).
/// Поверх лежат боксы побольше, 4×4×4 кубика: пустой бокс луч перешагивает целиком.
/// </summary>
public sealed class BoxScene
{
    /// <summary>Сторона бокса в кубиках. То же число — в шейдере PgLive.</summary>
    public const int Side = 4;

    /// <summary>Номер кубика с единицы, по наборам подряд.</summary>
    public uint[] Cells { get; }

    /// <summary>Есть ли в боксе хоть что-нибудь.</summary>
    public uint[] Blocks { get; }

    /// <summary>По два числа на занятый кубик: цвет и свечение.</summary>
    public uint[] Looks { get; }

    /// <summary>Где начинаются кубики и боксы каждого набора.</summary>
    public (int Cells, int Blocks)[] Starts { get; }

    public BoxScene(IReadOnlyList<ColorCells> volumes)
    {
        Cells = new uint[volumes.Sum(v => v.Cells.Length)];
        Blocks = new uint[volumes.Sum(v => Across(v.X) * Across(v.Y) * Across(v.Z))];
        Looks = new uint[volumes.Sum(v => v.Cells.Count(c => c != 0)) * 2];
        Starts = new (int, int)[volumes.Count];
        int cell = 0, block = 0, found = 0;
        for (int i = 0; i < volumes.Count; i++)
        {
            Starts[i] = (cell, block);
            Fill(volumes[i], cell, block, ref found);
            cell += volumes[i].Cells.Length;
            block += Across(volumes[i].X) * Across(volumes[i].Y) * Across(volumes[i].Z);
        }
    }

    /// <summary>Сколько боксов вдоль стороны.</summary>
    public static int Across(int cells) => (cells + Side - 1) / Side;

    private void Fill(ColorCells v, int cell, int block, ref int found)
    {
        int wide = Across(v.X), tall = Across(v.Y);
        for (int at = 0, z = 0; z < v.Z; z++)
            for (int y = 0; y < v.Y; y++)
                for (int x = 0; x < v.X; x++, at++)
                {
                    if (v.Cells[at] == 0) continue;
                    (Looks[found * 2], Looks[found * 2 + 1]) = (v.Cells[at], v.Glows[at]);
                    Cells[cell + at] = (uint)++found;
                    Blocks[block + x / Side + wide * (y / Side + tall * (z / Side))] = 1;
                }
    }
}
