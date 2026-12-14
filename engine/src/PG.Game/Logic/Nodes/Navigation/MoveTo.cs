using System.Numerics;

namespace PG.Logic;

public static partial class NavigationNodes
{
    /// <summary>Агент: идти к точке, SetDestination.</summary>
    [LogicNode("Navigation")]
    public static void MoveTo(ObjectLink target, Vector3 destination)
    {
        var agent = target.Get<NavAgent>();
        agent.SetDestination(destination);
        target.Set(agent);
    }
}
