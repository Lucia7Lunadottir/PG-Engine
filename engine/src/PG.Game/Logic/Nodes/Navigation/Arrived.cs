using System.Numerics;

namespace PG.Logic;

public static partial class NavigationNodes
{
    /// <summary>Агент: дошёл.</summary>
    [LogicNode("Navigation")]
    public static bool Arrived(ObjectLink target) => target.Has<NavAgent2D>() ? target.Get<NavAgent2D>().Arrived : target.Get<NavAgent>().Arrived;
}
