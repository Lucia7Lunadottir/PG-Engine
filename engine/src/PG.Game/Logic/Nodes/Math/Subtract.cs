using System.Numerics;

namespace PG.Logic;

public static partial class MathNodes
{
    /// <summary>Разность: a − b.</summary>
    [LogicNode("Math")] public static float Subtract(float a, float b) => a - b;

    /// <summary>Разность векторов: по каждой оси (например, «от меня до цели»).</summary>
    [LogicNode("Math")] public static Vector3 Subtract(Vector3 a, Vector3 b) => a - b;
}
