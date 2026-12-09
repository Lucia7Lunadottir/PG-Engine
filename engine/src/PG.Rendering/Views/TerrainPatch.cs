using System.Buffers;
using System.Runtime.InteropServices;
using PG.Core;
using PG.Core.Terrains;
using Stride.Core.Mathematics;

namespace PG.Rendering.Views;

/// <summary>
/// Мазок кистью меняет одну-две полосы строки земли. Эти полосы распаковываются прямо в прежние массивы,
/// а перестраиваются только куски, где точки правда другие. Новых массивов на мазок нет: иначе на большой земле
/// каждое движение мыши давало мегабайты мусора, и сборщик мусора тормозил кадр.
/// </summary>
internal sealed class TerrainPatch
{
    private string heightText = "", paintText = "";
    private string[] heightBands = [], paintBands = [];
    private string rest = "";                   // всё, кроме лепки и краски: поменялось — читать заново
    private bool plain;                         // без сплайнов и правил
    private float[] heights = [];               // лепка и краска как в файле; у земли без сплайнов и правил — это и есть сетка
    private Color[] colors = [];

    /// <summary>
    /// Новая сетка на месте старой и какие куски перестроить; null — так нельзя (другой размер, старая строка, испорченная полоса):
    /// тогда земля читается заново целиком, а Remember запоминает её.
    /// </summary>
    public bool[]? Apply(TerrainGrid grid, ComponentReader c, int across)
    {
        int side = grid.Side;
        if (TerrainData.Side(c) != side || Rest(c) != rest) return null;
        string ht = c.Text("Heights", ""), pt = c.Text("Paint", "");
        // строка та же — полосы не нужны (у новой земли краска вообще пустая)
        string[] hb = ht == heightText ? heightBands : TerrainData.Bands(ht) ?? [], pb = pt == paintText ? paintBands : TerrainData.Bands(pt) ?? [];
        if (ht != heightText && hb.Length != heightBands.Length || pt != paintText && pb.Length != paintBands.Length || hb.Length == 0 && ht != heightText || pb.Length == 0 && pt != paintText) return null;
        var changed = new bool[across * across];
        if (!ReferenceEquals(hb, heightBands))
            for (int b = 0; b < hb.Length; b++)
                if (hb[b] != heightBands[b] && !Patch(hb[b], b, side, sizeof(float), MemoryMarshal.AsBytes(heights.AsSpan()), changed, across, plain)) return null;
        if (!ReferenceEquals(pb, paintBands))
            for (int b = 0; b < pb.Length; b++)
                if (pb[b] != paintBands[b] && !Patch(pb[b], b, side, TerrainData.Layers, MemoryMarshal.AsBytes(colors.AsSpan()), changed, across, plain)) return null;
        (heightBands, paintBands, heightText, paintText) = (hb, pb, ht, pt);
        if (!plain)
        {
            // сплайны и правила считаются по всей земле заново, но в те же массивы сетки
            heights.CopyTo(grid.Heights, 0);
            var paint = MemoryMarshal.AsBytes(grid.Colors.AsSpan());
            MemoryMarshal.AsBytes(colors.AsSpan()).CopyTo(paint);
            var bytes = paint.ToArray();
            LandShape.Apply(c, grid.Heights, bytes, side, grid.Size);
            bytes.CopyTo(paint);
        }
        return changed;
    }

    /// <summary>Запомнить землю, прочитанную целиком.</summary>
    public void Remember(TerrainGrid grid, ComponentReader c)
    {
        (heightText, paintText) = (c.Text("Heights", ""), c.Text("Paint", ""));
        heightBands = TerrainData.Bands(heightText) ?? [];
        paintBands = TerrainData.Bands(paintText) ?? [];
        (rest, plain) = (Rest(c), LandShape.Plain(c));
        if (plain) (heights, colors) = (grid.Heights, grid.Colors);
        else
        {
            heights = TerrainData.Heights(c.Text("Heights", ""), grid.Side);
            colors = MemoryMarshal.Cast<byte, Color>(TerrainData.Paint(c.Text("Paint", ""), grid.Side)).ToArray();
        }
    }

    private static string Rest(ComponentReader c) =>
        c.Values.ValueKind != System.Text.Json.JsonValueKind.Object ? "" :
            string.Join("\n", c.Values.EnumerateObject().Where(p => p.Name is not ("Heights" or "Paint")).Select(p => p.Name + "=" + p.Value.GetRawText()));

    /// <summary>Распаковать полосу во временный буфер, отметить куски, где точки другие, и переложить на место.</summary>
    private static bool Patch(string band, int b, int side, int perPoint, Span<byte> into, bool[] changed, int across, bool exact)
    {
        int top = b * TerrainData.BandRows, rows = Math.Min(TerrainData.BandRows, side - top);
        if (rows <= 0) return false;
        int row = side * perPoint, length = rows * row;
        var temp = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            var fresh = temp.AsSpan(0, length);
            if (!TerrainData.Fill(band, fresh)) return false;
            var old = into.Slice(top * row, length);
            for (int r = 0; r < rows; r++)
            {
                int z = top + r;
                for (int cx = 0; cx < across; cx++)
                {
                    // как Differs у TerrainView: кусок видит и соседнюю точку, от неё свет на краю
                    int left = Math.Max(0, cx * TerrainChunk.Cells - 1), right = Math.Min(side, (cx + 1) * TerrainChunk.Cells + 2);
                    if (exact && fresh.Slice(r * row + left * perPoint, (right - left) * perPoint).SequenceEqual(old.Slice(r * row + left * perPoint, (right - left) * perPoint))) continue;
                    for (int cz = Math.Max(0, (z - 1) / TerrainChunk.Cells - 1); cz < across; cz++)
                    {
                        int z0 = cz * TerrainChunk.Cells - 2, z1 = (cz + 1) * TerrainChunk.Cells + 2;      // с запасом: от соседей зависит склон
                        if (z1 < z) continue;
                        if (z0 > z) break;
                        changed[cz * across + cx] = true;
                    }
                }
            }
            fresh.CopyTo(old);
            return true;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(temp);
        }
    }
}
