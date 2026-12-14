using System.Numerics;

namespace PG.Logic;

public static partial class NavigationNodes
{
    /// <summary>Агент: стоять.</summary>
    [LogicNode("Navigation")]
    public static void StopAgent(ObjectLink target, bool stop = true)
    {
        var agent = target.Get<NavAgent>();
        agent.IsStopped = stop;
        target.Set(agent);
    }
}
