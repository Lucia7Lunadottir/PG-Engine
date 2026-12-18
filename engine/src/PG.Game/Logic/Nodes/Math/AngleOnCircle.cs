using System.Numerics;

namespace PG.Logic;

public static partial class MathNodes
{
    /// <summary>На каком угле круга вокруг центра стоит точка, в градусах от 0 до 360.</summary>
    [LogicNode("Math", Out = "Angle")] public static float AngleOnCircle(Vector3 center, Vector3 point) => Circle.Angle(center, point);
}
