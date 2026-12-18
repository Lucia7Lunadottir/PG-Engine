using System.Numerics;

namespace PG;

/// <summary>
/// Один спрайт, вырезанный из картинки в «Редакторе спрайтов» (её 19.12: «можно делить на спрайты»). Лежит в паспорте
/// картинки (.meta, «import» → Sprites); SpriteRenderer берёт его по имени (поле Slice).
/// </summary>
public struct SpriteSliceRow
{
    public string Name;

    /// <summary>Левый верхний угол в пикселях картинки (x вправо, y вниз).</summary>
    public Vector2 Position;

    /// <summary>Ширина и высота в пикселях.</summary>
    public Vector2 Size;

    /// <summary>Точка опоры в долях куска: (0.5, 0.5) — середина, (0.5, 0) — низ по центру.</summary>
    [Default(0.5f, 0.5f)]
    public Vector2 Pivot;
}
