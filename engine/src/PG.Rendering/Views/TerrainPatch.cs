using System.Buffers;
using System.Runtime.InteropServices;
using PG.Core;
using PG.Core.Terrains;

namespace PG.Rendering.Views;

/// <summary>
/// Мазок кистью меняет одну-две полосы строки земли. Эти полосы распаковываются прямо в прежние массивы,
/// а перестраиваются только куски, где точки правда другие. Новых массивов на мазок нет: иначе на большой земле
/// каждое движение мыши давало мегабайты мусора, и сборщик мусора тормозил кадр.
/// </summary>
internal sealed class TerrainPatch
{
    /// <summary>Поле строкой и куда оно ложится: байт на точку в строке, в массиве и с какого байта точки.</summary>
    private sealed record Source(string Name, int PerPoint, int Stride, int Offset)
    {
        public string Text = "";
        public string[] Bands = [];
    }

    private readonly Source heightsField = new("Heights", sizeof(float), sizeof(float), 0);
    private readonly Source low = new("Paint", TerrainData.PerField, TerrainData.Layers, 0), high = new("Paint2", TerrainData.PerField, TerrainData.Layers, TerrainData.PerField);
    private string rest = "";                   // всё, кроме лепки и краски: поменялось — читать заново
    private bool plain;                         // без сплайнов и правил
    private float[] heights = [];               // лепка и краска как в файле; у земли без сплайнов и правил — это и есть сетка
    private byte[] weights = [];

    /// <summary>
    /// Новая сетка на месте старой и какие куски перестроить; null — так нельзя (другой размер, старая строка, испорченная полоса):
    /// тогда земля читается заново целиком, а Remember запоминает её.
    /// </summary>
    public bool[]? Apply(TerrainGrid grid, ComponentReader c, int across)
    {
        if (TerrainData.Side(c) != grid.Side || Rest(c) != rest) return null;
        var changed = new bool[across * across];
        if (!Take(heightsField, c, MemoryMarshal.AsBytes(heights.AsSpan()), grid.Side, changed, across)
            || !Take(low, c, weights, grid.Side, changed, across) || !Take(high, c, weights, grid.Side, changed, across)) return null;
        if (!plain)
        {
            // сплайны и правила считаются по всей земле заново, но в те же массивы сетки
            heights.CopyTo(grid.Heights, 0);
            weights.CopyTo(grid.Weights, 0);
            LandShape.Apply(c, grid.Heights, grid.Weights, grid.Side, grid.Size);
        }
        return changed;
    }

    /// <summary>Запомнить землю, прочитанную целиком.</summary>
    public void Remember(TerrainGrid grid, ComponentReader c)
    {
        foreach (var field in (Source[])[heightsField, low, high])
        {
            field.Text = c.Text(field.Name, "");
            field.Bands = TerrainData.Bands(field.Text) ?? [];
        }
        (rest, plain) = (Rest(c), LandShape.Plain(c));
        if (plain) (heights, weights) = (grid.Heights, grid.Weights);
        else (heights, weights) = (TerrainData.Heights(c.Text("Heights", ""), grid.Side), TerrainData.Weights(c, grid.Side));
    }

    private static string Rest(ComponentReader c) =>
        c.Values.ValueKind != System.Text.Json.JsonValueKind.Object ? "" :
            string.Join("\n", c.Values.EnumerateObject().Where(p => p.Name is not ("Heights" or "Paint" or "Paint2")).Select(p => p.Name + "=" + p.Value.GetRawText()));

    /// <summary>Поле поменялось — переложить его изменившиеся полосы. false — так нельзя, читать заново.</summary>
    private bool Take(Source field, ComponentReader c, Span<byte> into, int side, bool[] changed, int across)
    {
        string text = c.Text(field.Name, "");
        if (text == field.Text) return true;                    // строка та же (у новой земли краска вообще пустая)
        if (TerrainData.Bands(text) is not { } bands || bands.Length != field.Bands.Length) return false;
        for (int b = 0; b < bands.Length; b++)
            if (bands[b] != field.Bands[b] && !Patch(bands[b], b, side, field, into, changed, across, plain))
                return false;
        (field.Text, field.Bands) = (text, bands);
        return true;
    }

    /// <summary>Распаковать полосу во временный буфер, отметить куски, где точки другие, и переложить на место.</summary>
    private static bool Patch(string band, int b, int side, Source field, Span<byte> into, bool[] changed, int across, bool exact)
    {
        int top = b * TerrainData.BandRows, rows = Math.Min(TerrainData.BandRows, side - top);
        if (rows <= 0) return false;
        int row = side * field.PerPoint, length = rows * row;
        var temp = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            var fresh = temp.AsSpan(0, length);
            if (!TerrainData.Fill(band, fresh)) return false;
            for (int r = 0; r < rows; r++)
            {
                int z = top + r;
                for (int cx = 0; cx < across; cx++)
                {
                    // как Differs у TerrainView: кусок видит и соседнюю точку, от неё свет на краю
                    int left = Math.Max(0, cx * TerrainChunk.Cells - 1), right = Math.Min(side, (cx + 1) * TerrainChunk.Cells + 2);
                    if (exact && Same(fresh, r * row, into, z * side, left, right, field)) continue;
                    for (int cz = Math.Max(0, (z - 1) / TerrainChunk.Cells - 1); cz < across; cz++)
                    {
                        int z0 = cz * TerrainChunk.Cells - 2, z1 = (cz + 1) * TerrainChunk.Cells + 2;      // с запасом: от соседей зависит склон
                        if (z1 < z) continue;
                        if (z0 > z) break;
                        changed[cz * across + cx] = true;
                    }
                }
                for (int x = 0; x < side; x++)
                    fresh.Slice(r * row + x * field.PerPoint, field.PerPoint).CopyTo(into.Slice((z * side + x) * field.Stride + field.Offset, field.PerPoint));
            }
            return true;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(temp);
        }
    }

    private static bool Same(Span<byte> fresh, int from, Span<byte> into, int point, int left, int right, Source field)
    {
        if (field.Stride == field.PerPoint)
            return fresh.Slice(from + left * field.PerPoint, (right - left) * field.PerPoint).SequenceEqual(into.Slice((point + left) * field.Stride, (right - left) * field.PerPoint));
        for (int x = left; x < right; x++)
            if (!fresh.Slice(from + x * field.PerPoint, field.PerPoint).SequenceEqual(into.Slice((point + x) * field.Stride + field.Offset, field.PerPoint)))
                return false;
        return true;
    }
}
