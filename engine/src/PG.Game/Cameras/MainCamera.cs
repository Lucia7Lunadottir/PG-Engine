using System.Numerics;

namespace PG;

/// <summary>
/// Камера, из которой смотрит игрок, как Camera.main в Unity: перевести точку мира в точку экрана и обратно.
/// <code>
/// var head = MainCamera.WorldToScreenPoint(transform.Position + Vector3.UnitY * 2);   // полоска здоровья над пони
/// if (head.Z > 0) …                                                                    // Z — метров до точки; ≤ 0 — она за спиной
/// var spot = MainCamera.ScreenToWorldPoint(new Vector3(x, y, 10));                     // точка в 10 м за экраном
/// </code>
/// Экран — в пикселях от левого нижнего угла; Viewport — то же в долях экрана, от 0 до 1. Камеры нет — всё нули.
/// </summary>
public static class MainCamera
{
    /// <summary>Где камера.</summary>
    public static Vector3 Position => World.Current?.View?.Position ?? Vector3.Zero;

    /// <summary>Как повёрнута: смотрит вдоль −Z этого поворота (transform.Forward).</summary>
    public static Quaternion Rotation => World.Current?.View?.Rotation ?? Quaternion.Identity;

    /// <summary>Угол обзора по вертикали, в градусах.</summary>
    public static float FieldOfView => World.Current?.View?.FieldOfView ?? 60;

    /// <summary>Размер картинки игры в пикселях.</summary>
    public static Vector2 PixelSize => World.Current?.ViewPixels ?? new Vector2(1920, 1080);

    /// <summary>Точка мира → доли экрана (0…1 слева направо и снизу вверх); Z — метров перед камерой.</summary>
    public static Vector3 WorldToViewportPoint(Vector3 place)
    {
        if (World.Current is not { View: { } view } world) return Vector3.Zero;
        var local = Vector3.Transform(place - view.Position, Quaternion.Inverse(view.Rotation));
        float depth = -local.Z;
        if (world.ViewOrthographicSize is { } half)
            return new Vector3((local.X / (half * world.ViewAspect) + 1) / 2, (local.Y / half + 1) / 2, depth);
        float tan = Tan(view.FieldOfView);
        float safe = MathF.Abs(depth) < 1e-5f ? 1e-5f : depth;
        float x = local.X / (safe * tan * world.ViewAspect);
        float y = local.Y / (safe * tan);
        return new Vector3((x + 1) / 2, (y + 1) / 2, depth);
    }

    /// <summary>Доли экрана (0…1) и Z — метров перед камерой → точка мира.</summary>
    public static Vector3 ViewportToWorldPoint(Vector3 viewport)
    {
        if (World.Current is not { View: { } view } world) return Vector3.Zero;
        float depth = viewport.Z;
        if (world.ViewOrthographicSize is { } half)
            return view.Position + Vector3.Transform(new Vector3((viewport.X * 2 - 1) * half * world.ViewAspect, (viewport.Y * 2 - 1) * half, -depth), view.Rotation);
        float tan = Tan(view.FieldOfView);
        var local = new Vector3((viewport.X * 2 - 1) * tan * world.ViewAspect * depth, (viewport.Y * 2 - 1) * tan * depth, -depth);
        return view.Position + Vector3.Transform(local, view.Rotation);
    }

    /// <summary>Точка мира → пиксели экрана от левого нижнего угла; Z — метров перед камерой (≤ 0 — за спиной).</summary>
    public static Vector3 WorldToScreenPoint(Vector3 place)
    {
        var viewport = WorldToViewportPoint(place);
        var size = PixelSize;
        return new Vector3(viewport.X * size.X, viewport.Y * size.Y, viewport.Z);
    }

    /// <summary>Пиксели экрана (от левого нижнего угла) и Z — метров перед камерой → точка мира.</summary>
    public static Vector3 ScreenToWorldPoint(Vector3 screen)
    {
        var size = PixelSize;
        return ViewportToWorldPoint(new Vector3(screen.X / size.X, screen.Y / size.Y, screen.Z));
    }

    /// <summary>Луч из камеры через точку экрана (пиксели): откуда и куда (длина 1).</summary>
    public static (Vector3 From, Vector3 Direction) ScreenPointToRay(Vector2 screen)
    {
        var far = ScreenToWorldPoint(new Vector3(screen, 1));
        if (World.Current?.ViewOrthographicSize is not null)          // ортокамера: лучи параллельны, начало — на плоскости камеры
            return (ScreenToWorldPoint(new Vector3(screen, 0)), Vector3.Transform(-Vector3.UnitZ, Rotation));
        return (Position, Vector3.Normalize(far - Position));
    }

    /// <summary>Видна ли точка: перед камерой и внутри кадра.</summary>
    public static bool Sees(Vector3 place)
    {
        var viewport = WorldToViewportPoint(place);
        return viewport.Z > 0 && viewport.X is >= 0 and <= 1 && viewport.Y is >= 0 and <= 1;
    }

    private static float Tan(float fieldOfView) => MathF.Tan(fieldOfView * MathF.PI / 360);
}
