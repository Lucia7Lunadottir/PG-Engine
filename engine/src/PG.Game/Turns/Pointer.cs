using System.Numerics;

namespace PG;

/// <summary>
/// Куда показывает курсор (или палец) в мире — как Camera.ScreenPointToRay в Unity. Для стратегий: выбрать клетку, юнит.
/// <c>if (Pointer.Ground(out var place)) …</c> — точка на земле под курсором; <c>Pointer.Object</c> — объект под курсором.
/// </summary>
public static class Pointer
{
    /// <summary>Курсор на экране: −1…1 от середины, вверх — плюс (как Mouse/Position в управлении).</summary>
    public static Vector2 Screen => World.Current?.Input.Now is { } now
        ? (now.Value("Touch/Press") > 0 ? now.Vector("Touch/Position") : now.Vector("Mouse/Position")) : Vector2.Zero;

    /// <summary>Нажата ли левая кнопка мыши или палец на экране.</summary>
    public static bool Down => World.Current?.Input.Now is { } now && (now.Value("Mouse/Left") > 0 || now.Value("Touch/Press") > 0);

    /// <summary>Курсор в пикселях экрана от левого нижнего угла — как ждёт MainCamera.</summary>
    public static Vector2 Pixels => (Screen + Vector2.One) / 2 * MainCamera.PixelSize;

    /// <summary>
    /// Точка под курсором в плоскости 2D-игры (Z = 0): куда тянуть карту, где щёлкнули. У камеры 2D (ортокамеры) и у обычной.
    /// </summary>
    public static Vector2 Flat
    {
        get
        {
            if (!Ray(out var from, out var direction) || MathF.Abs(direction.Z) < 1e-5f) return Vector2.Zero;
            var place = from + direction * (-from.Z / direction.Z);
            return new Vector2(place.X, place.Y);
        }
    }

    /// <summary>Луч из камеры через курсор: откуда и куда (длина 1). У ортокамеры лучи параллельны. Нет камеры — false.</summary>
    public static bool Ray(out Vector3 from, out Vector3 direction)
    {
        (from, direction) = (Vector3.Zero, -Vector3.UnitY);
        if (World.Current is not { View: not null }) return false;
        (from, direction) = MainCamera.ScreenPointToRay(Pixels);
        return true;
    }

    /// <summary>Что под курсором (с коллайдером): объект и точка.</summary>
    public static bool Hit(out RayHit hit, float distance = 1000)
    {
        hit = default;
        return Ray(out var from, out var direction) && Physics.Raycast(from, direction, out hit, distance);
    }

    /// <summary>Объект под курсором; пусто — ничего.</summary>
    public static ObjectLink Object => Hit(out var hit) ? hit.Object : default;

    /// <summary>
    /// Точка под курсором: на том, во что попал луч, а если ни во что — на ровной земле на высоте height (у сетки — её высота).
    /// </summary>
    public static bool Ground(out Vector3 place, float? height = null)
    {
        place = default;
        if (!Ray(out var from, out var direction)) return false;
        if (Physics.Raycast(from, direction, out var hit, 1000))
        {
            place = hit.Point;
            return true;
        }
        float y = height ?? Grid.Current().Origin.Y;
        if (MathF.Abs(direction.Y) < 1e-4f || (y - from.Y) / direction.Y < 0) return false;
        place = from + direction * ((y - from.Y) / direction.Y);
        return true;
    }

    /// <summary>Середина клетки под курсором (Grid): куда идти, что выделить.</summary>
    public static Vector3 Cell => Ground(out var place) ? Grid.Snap(place) : Vector3.Zero;
}
