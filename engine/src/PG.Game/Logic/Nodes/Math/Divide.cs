using System.Numerics;

namespace PG.Logic;

public static partial class MathNodes
{
    /// <summary>Частное: a ÷ b. На ноль — бесконечность, как в C#.</summary>
    [LogicNode("Math")] public static float Divide(float a = 1, float b = 1) => a / b;

    /// <summary>Вектор, уменьшенный в b раз.</summary>
    [LogicNode("Math")] public static Vector3 Divide(Vector3 a, float b = 1) => a / b;
}
