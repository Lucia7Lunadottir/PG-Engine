using System.Numerics;

namespace PG.Logic;

public static partial class NavigationNodes
{
    /// <summary>Агент (NavAgent или NavAgent2D): идти к точке, SetDestination.</summary>
    [LogicNode("Navigation")]
    public static void MoveTo(ObjectLink target, Vector3 destination)
    {
        if (target.Has<NavAgent2D>())
        {
            var flat = target.Get<NavAgent2D>();
            flat.SetDestination(destination);
            target.Set(flat);
            return;
        }
        var agent = target.Get<NavAgent>();
        agent.SetDestination(destination);
        target.Set(agent);
    }
}
