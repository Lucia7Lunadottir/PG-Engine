using System.Numerics;

namespace PG.Logic;

public static partial class MathNodes
{
    /// <summary>Произведение: a × b.</summary>
    [LogicNode("Math")] public static float Multiply(float a = 1, float b = 1) => a * b;

    /// <summary>Вектор, растянутый в b раз.</summary>
    [LogicNode("Math")] public static Vector3 Multiply(Vector3 a, float b = 1) => a * b;

    /// <summary>Вектор, растянутый в a раз.</summary>
    [LogicNode("Math")] public static Vector3 Multiply(float a = 1, Vector3 b = default) => a * b;
}
