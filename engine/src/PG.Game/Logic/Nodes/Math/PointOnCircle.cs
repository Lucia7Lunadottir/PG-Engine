using System.Numerics;

namespace PG.Logic;

public static partial class MathNodes
{
    /// <summary>Точка на круге: центр, радиус в метрах, угол в градусах (0 — справа от центра, вдоль +X).</summary>
    [LogicNode("Math", Out = "Point")] public static Vector3 PointOnCircle(Vector3 center, float radius, float angle) => Circle.Point(center, radius, angle);
}
