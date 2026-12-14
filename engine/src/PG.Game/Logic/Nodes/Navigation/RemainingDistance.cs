using System.Numerics;

namespace PG.Logic;

public static partial class NavigationNodes
{
    /// <summary>Агент: сколько осталось.</summary>
    [LogicNode("Navigation", Out = "Value")]
    public static float RemainingDistance(ObjectLink target) => target.Get<NavAgent>().RemainingDistance;
}
