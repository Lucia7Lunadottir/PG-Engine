using System.Numerics;

namespace PG.Logic;

public static partial class NavigationNodes
{
    /// <summary>Ближайшее проходимое место.</summary>
    [LogicNode("Navigation", Out = "Value")]
    public static Vector3 NearestPlace(Vector3 point) => (Nav.Nearest(point) ?? Nav2D.Nearest(point) ?? point);
}
