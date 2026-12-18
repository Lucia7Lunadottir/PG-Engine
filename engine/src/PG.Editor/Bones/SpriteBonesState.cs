using System.Numerics;
using System.Text.Json;

namespace PG.Editor.Bones;

/// <summary>Кость на картинке: начало и конец в пикселях куска картинки (от его левого верхнего угла).</summary>
public sealed record BoneShown(string Id, string Name, Vector2 Start, Vector2 End)
{
    public static BoneShown Read(JsonElement row) => new(
        row.GetProperty("id").GetString() ?? "", row.GetProperty("name").GetString() ?? "", Pair(row, "start"), Pair(row, "end"));

    internal static Vector2 Pair(JsonElement row, string name) =>
        row.TryGetProperty(name, out var pair) && pair.ValueKind == JsonValueKind.Array && pair.GetArrayLength() == 2
            ? new Vector2(pair[0].GetSingle(), pair[1].GetSingle())
            : Vector2.Zero;
}

/// <summary>Что показывает окно «Кости спрайта» — ответ редактора на bones_state (app/sprite_bones.py).</summary>
/// <param name="Sprite">id спрайта со SpriteSkin; пусто — такого не выделено.</param>
/// <param name="Name">Имя спрайта в «Иерархии».</param>
/// <param name="Picture">Картинка спрайта: путь от папки проекта.</param>
/// <param name="Whole">Размер всей картинки в пикселях.</param>
/// <param name="Corner">Левый верхний угол куска, который показывает спрайт.</param>
/// <param name="Size">Размер куска в пикселях.</param>
/// <param name="Bones">Кости по порядку: как их собирает движок.</param>
/// <param name="Chosen">id выбранной кости: следующая растёт от неё; пусто — от самого спрайта.</param>
public sealed record SpriteBonesState(string Sprite, string Name, string Picture, Vector2 Whole, Vector2 Corner, Vector2 Size, IReadOnlyList<BoneShown> Bones, string Chosen)
{
    public static readonly SpriteBonesState Empty = new("", "", "", Vector2.Zero, Vector2.Zero, Vector2.Zero, [], "");

    public static SpriteBonesState Read(JsonElement answer)
    {
        var piece = answer.GetProperty("piece");
        bool shown = piece.ValueKind == JsonValueKind.Object;
        return new(
            answer.GetProperty("sprite").GetString() ?? "",
            answer.GetProperty("name").GetString() ?? "",
            shown ? piece.GetProperty("picture").GetString() ?? "" : "",
            shown ? new Vector2(piece.GetProperty("width").GetSingle(), piece.GetProperty("height").GetSingle()) : Vector2.Zero,
            shown ? BoneShown.Pair(piece, "corner") : Vector2.Zero,
            shown ? BoneShown.Pair(piece, "size") : Vector2.Zero,
            [.. answer.GetProperty("bones").EnumerateArray().Select(BoneShown.Read)],
            answer.GetProperty("chosen").GetString() ?? "");
    }
}
