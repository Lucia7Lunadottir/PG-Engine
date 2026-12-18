using System.Numerics;

namespace PG.Navigation.Flat;

/// <summary>Кто ходит в виде сбоку: размер тела и прыжок. Для каждого такого — свой граф.</summary>
public readonly record struct Jumper(float Width, float Height, float JumpHeight, float Speed, float Gravity)
{
    /// <summary>Те же числа с точностью до сантиметров: похожие агенты делят один граф.</summary>
    public Jumper Rounded() => new(Round(Width), Round(Height), Round(JumpHeight), Round(Speed), Round(Gravity));

    private static float Round(float value) => MathF.Round(value * 20) / 20;
}

/// <summary>Как дойти до точки шага: пешком, прыжком или упасть с края.</summary>
public enum StepKind
{
    Walk,
    Jump,
    Fall,
}

/// <summary>Шаг пути в виде сбоку: куда (ноги) и как; Time — сколько длится прыжок.</summary>
public readonly record struct FlatStep(Vector2 Point, StepKind Kind, float Time = 0);
