using System.Text.Json;

namespace PG.Editor.Tiles;

/// <summary>Что показывает «Палитра плиток» — ответ редактора на команду tiles_state.</summary>
/// <param name="Tilemap">Имя поля плиток, которым рисует инструмент; пусто — его нет.</param>
/// <param name="Tiles">Картинки клеток листа по номерам плиток (слева направо, сверху вниз).</param>
/// <param name="Columns">Сколько клеток в ряду листа: так же они стоят и в палитре.</param>
/// <param name="Tile">Номер плитки, которой рисует инструмент.</param>
/// <param name="Hint">Ключ перевода: почему палитра пустая; пусто — не пустая.</param>
public sealed record TilePaletteState(string Tilemap, IReadOnlyList<string> Tiles, int Columns, int Tile, string Hint)
{
    public static readonly TilePaletteState Empty = new("", [], 1, 0, "tiles.palette_no_tilemap");

    public static TilePaletteState Read(JsonElement answer) => new(
        answer.GetProperty("tilemap").GetString() ?? "",
        [.. answer.GetProperty("tiles").EnumerateArray().Select(tile => tile.GetString() ?? "")],
        Math.Max(1, answer.GetProperty("columns").GetInt32()),
        answer.GetProperty("tile").GetInt32(),
        answer.GetProperty("hint").GetString() ?? "");
}
