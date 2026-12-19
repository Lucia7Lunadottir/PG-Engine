using System.Numerics;

namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Дотянуться до точки (IK).</summary>
    [Node(Category = "Animation")]
    [LogicCode("$Target.Get<Animator>().Reach(\"%Bone\", $Point, $Weight);")]
    public sealed class AnimReach : GraphNode
    {
        [Input]
        public Flow Do;

        [Input]
        public ObjectLink Target;

        [Input]
        public Vector3 Point;

        [Output]
        public Flow Then;

        public string Bone = "HandR";

        [Input<float>]
        [Min(0f)]
        [Max(1f)]
        public float Weight = 1f;
    }
}
