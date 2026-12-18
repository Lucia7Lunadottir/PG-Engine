using System.Numerics;
using System.Text.Json;

namespace PG.Editor.Sprites;

/// <summary>Спрайт, вырезанный из картинки: имя, кусок в пикселях (угол слева сверху, размер), опора в долях куска.</summary>
public sealed record SpriteSliceShown(string Name, Vector2 Position, Vector2 Size, Vector2 Pivot)
{
    public static SpriteSliceShown Read(JsonElement row) => new(
        row.GetProperty("Name").GetString() ?? "", Pair(row, "Position"), Pair(row, "Size"), Pair(row, "Pivot"));

    private static Vector2 Pair(JsonElement row, string name) =>
        row.TryGetProperty(name, out var pair) && pair.ValueKind == JsonValueKind.Array && pair.GetArrayLength() == 2
            ? new Vector2(pair[0].GetSingle(), pair[1].GetSingle())
            : Vector2.Zero;
}

/// <summary>Что показывает «Редактор спрайтов» — ответ редактора на sprites_state (app/sprite_editor.py).</summary>
/// <param name="Picture">Картинка: путь от папки проекта; пусто — не выбрана.</param>
/// <param name="Width">Ширина картинки в пикселях.</param>
/// <param name="Height">Высота картинки в пикселях.</param>
/// <param name="Sprites">Вырезанные спрайты по порядку.</param>
/// <param name="Pivots">Имена опор для выбора: Center, Bottom…</param>
public sealed record SpriteEditorState(string Picture, int Width, int Height, IReadOnlyList<SpriteSliceShown> Sprites, IReadOnlyList<string> Pivots)
{
    public static readonly SpriteEditorState Empty = new("", 0, 0, [], []);

    public static SpriteEditorState Read(JsonElement answer) => new(
        answer.GetProperty("picture").GetString() ?? "",
        answer.GetProperty("width").GetInt32(),
        answer.GetProperty("height").GetInt32(),
        [.. answer.GetProperty("sprites").EnumerateArray().Select(SpriteSliceShown.Read)],
        [.. answer.GetProperty("pivots").EnumerateArray().Select(pivot => pivot.GetString() ?? "")]);

    public SpriteSliceShown? Find(string name) => Sprites.FirstOrDefault(sprite => sprite.Name == name);

    /// <summary>Имя опоры, которой равна точка; не нашлась — Center.</summary>
    public static string PivotName(Vector2 pivot) => Points.FirstOrDefault(pair => Vector2.Distance(pair.Value, pivot) < .01f).Key ?? "Center";

    private static readonly Dictionary<string, Vector2> Points = new()
    {
        ["Center"] = new(.5f, .5f), ["Bottom"] = new(.5f, 0), ["Top"] = new(.5f, 1), ["Left"] = new(0, .5f), ["Right"] = new(1, .5f),
        ["BottomLeft"] = new(0, 0), ["BottomRight"] = new(1, 0), ["TopLeft"] = new(0, 1), ["TopRight"] = new(1, 1),
    };
}
