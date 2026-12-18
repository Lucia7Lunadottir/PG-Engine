using System.Numerics;

namespace PG.Logic;

public static partial class NavigationNodes
{
    /// <summary>Агент: следовать за объектом.</summary>
    [LogicNode("Navigation")]
    public static void FollowObject(ObjectLink target, ObjectLink leader)
    {
        if (target.Has<NavAgent2D>())
        {
            var flat = target.Get<NavAgent2D>();
            flat.Follow = leader;
            target.Set(flat);
            return;
        }
        var agent = target.Get<NavAgent>();
        agent.Follow = leader;
        target.Set(agent);
    }
}
