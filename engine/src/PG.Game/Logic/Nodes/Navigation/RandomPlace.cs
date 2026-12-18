using System.Numerics;

namespace PG.Logic;

public static partial class NavigationNodes
{
    /// <summary>Случайное проходимое место.</summary>
    [LogicNode("Navigation", Out = "Value")]
    public static Vector3 RandomPlace(Vector3 center, float radius = 10) => (Nav.Random(center, radius) ?? Nav2D.Random(center, radius) ?? center);
}
