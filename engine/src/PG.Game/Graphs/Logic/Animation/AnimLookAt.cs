using System.Numerics;

namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Смотреть на точку (кость).</summary>
    [Node(Category = "Animation")]
    [LogicCode("$Target.Get<Animator>().LookAt(\"%Bone\", $Point, $Weight);")]
    public sealed class AnimLookAt : GraphNode
    {
        [Input]
        public Flow Do;

        [Input]
        public ObjectLink Target;

        [Input]
        public Vector3 Point;

        [Output]
        public Flow Then;

        public string Bone = "Head";

        [Input<float>]
        [Min(0f)]
        [Max(1f)]
        public float Weight = 1f;
    }
}
