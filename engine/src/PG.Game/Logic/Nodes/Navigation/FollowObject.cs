using System.Numerics;

namespace PG.Logic;

public static partial class NavigationNodes
{
    /// <summary>Агент: следовать за объектом.</summary>
    [LogicNode("Navigation")]
    public static void FollowObject(ObjectLink target, ObjectLink leader)
    {
        var agent = target.Get<NavAgent>();
        agent.Follow = leader;
        target.Set(agent);
    }
}
