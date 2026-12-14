namespace PG.Core.Terrains;

/// <summary>
/// Следы вокруг камеры: квадрат, в каждой клетке — насколько продавлено. Карта едет за камерой, но клетка мира лежит всегда на одном месте памяти
/// (остаток от деления), поэтому ничего не перекладывается: край, который уехал, просто становится чистым.
/// </summary>
public sealed class TrackMap
{
    public const int Side = 1024;
    public const float Cell = .05f, Area = Side * Cell;

    private const float Rim = .35f;             // какая часть следа — пологий край

    private readonly byte[] cells = new byte[Side * Side];
    private readonly bool[] rows = new bool[Side];
    private int centerX = int.MinValue, centerZ, fadeRow;
    private float fadeOwed;

    public byte[] Cells => cells;

    /// <summary>Какие строки изменились; забрал — очисти.</summary>
    public bool[] Dirty { get; } = Enumerable.Repeat(true, Side).ToArray();

    private static int Wrap(int at) => at & (Side - 1);

    private static int Knot(float at) => (int)MathF.Floor(at / Cell);

    /// <summary>Камера здесь. fade — за сколько секунд след исчезает; 0 — никогда.</summary>
    public void Step(float x, float z, float delta, float fade)
    {
        if (!float.IsFinite(x) || !float.IsFinite(z)) return;
        int nowX = Knot(x), nowZ = Knot(z);
        if (centerX == int.MinValue || Math.Abs((long)nowX - centerX) >= Side || Math.Abs((long)nowZ - centerZ) >= Side)
            Clear();
        else
        {
            for (int i = Math.Min(centerX, nowX); i < Math.Max(centerX, nowX); i++)
                ClearColumn(Wrap(i + Side / 2));
            for (int i = Math.Min(centerZ, nowZ); i < Math.Max(centerZ, nowZ); i++)
                ClearRow(Wrap(i + Side / 2));
        }
        (centerX, centerZ) = (nowX, nowZ);
        if (fade > 0) Fade(delta, fade);
    }

    /// <summary>Поставить след: круг, к краю мельче. depth — от 0 до 1.</summary>
    public void Stamp(float x, float z, float radius, float depth)
    {
        if (centerX == int.MinValue || !float.IsFinite(x) || !float.IsFinite(z)) return;
        int reach = (int)MathF.Ceiling(radius / Cell), cx = Knot(x), cz = Knot(z);
        if (Math.Abs(cx - centerX) > Side / 2 - reach - 1 || Math.Abs(cz - centerZ) > Side / 2 - reach - 1)
            return;
        for (int dz = -reach; dz <= reach; dz++)
        {
            int row = Wrap(cz + dz);
            for (int dx = -reach; dx <= reach; dx++)
            {
                float ox = (cx + dx + .5f) * Cell - x, oz = (cz + dz + .5f) * Cell - z, far = MathF.Sqrt(ox * ox + oz * oz) / radius;
                if (far >= 1) continue;
                byte deep = (byte)(255 * depth * Math.Min(1, (1 - far) / Rim));
                ref byte cell = ref cells[row * Side + Wrap(cx + dx)];
                if (deep <= cell) continue;
                cell = deep;
                rows[row] = Dirty[row] = true;
            }
        }
    }

    /// <summary>По нескольку строк за кадр: вся карта обходится за секунду.</summary>
    private void Fade(float delta, float fade)
    {
        fadeOwed = Math.Min(fadeOwed + delta * Side, Side);
        int less = Math.Max(1, (int)(255 / fade));
        for (; fadeOwed >= 1; fadeOwed--, fadeRow = Wrap(fadeRow + 1))
        {
            if (!rows[fadeRow]) continue;
            bool left = false;
            foreach (ref byte cell in cells.AsSpan(fadeRow * Side, Side))
            {
                cell = (byte)Math.Max(0, cell - less);
                left |= cell > 0;
            }
            rows[fadeRow] = left;
            Dirty[fadeRow] = true;
        }
    }

    public void Clear()
    {
        Array.Clear(cells);
        Array.Clear(rows);
        Array.Fill(Dirty, true);
    }

    private void ClearRow(int row)
    {
        if (!rows[row]) return;
        cells.AsSpan(row * Side, Side).Clear();
        rows[row] = false;
        Dirty[row] = true;
    }

    private void ClearColumn(int column)
    {
        for (int row = 0; row < Side; row++)
        {
            if (!rows[row] || cells[row * Side + column] == 0) continue;
            cells[row * Side + column] = 0;
            Dirty[row] = true;
        }
    }
}
