using System.Numerics;

namespace PG.Logic;

public static partial class AnimationNodes
{
    /// <summary>Аниматор: что играет.</summary>
    [LogicNode("Animation", Out = "Value")]
    public static string AnimState(ObjectLink target) => target.Get<Animator>().State;
}
