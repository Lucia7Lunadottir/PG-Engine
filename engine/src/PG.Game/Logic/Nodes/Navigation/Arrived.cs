using System.Numerics;

namespace PG.Logic;

public static partial class NavigationNodes
{
    /// <summary>Агент: дошёл.</summary>
    [LogicNode("Navigation")]
    public static bool Arrived(ObjectLink target) => target.Get<NavAgent>().Arrived;
}
