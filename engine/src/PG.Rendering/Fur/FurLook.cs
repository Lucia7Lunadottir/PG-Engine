using PG.Core;

namespace PG.Rendering.Fur;

/// <summary>
/// Мех материала (её 10.12: «мех не готов»): Fur Shell, как в играх и в Blender. Модель рисуется ещё Shells раз,
/// каждый раз чуть раздутая вдоль нормалей — до Length метров; в каждой оболочке остаются только точки-волоски.
/// Length 0 — меха нет. Density — волосков на единицу развёртки, Thickness — толщина у корня (0…1 клетки),
/// Shade — насколько темнее у корня, Gravity — насколько кончики провисают вниз (доля длины).
/// </summary>
public sealed record FurLook(float Length = 0, float Density = 400, int Shells = 16, float Thickness = .8f, float Shade = .5f, float Gravity = .3f)
{
    public bool On => Length > 0 && Shells > 0;

    public static FurLook Read(ComponentReader c) => new(
        Math.Clamp(c.Float("FurLength", 0), 0, 2), Math.Clamp(c.Float("FurDensity", 400), 1, 5000), (int)Math.Clamp(c.Float("FurShells", 16), 1, 64),
        Math.Clamp(c.Float("FurThickness", .8f), .05f, 1), Math.Clamp(c.Float("FurShade", .5f), 0, 1), Math.Clamp(c.Float("FurGravity", .3f), -1, 2));
}
