using System.Numerics;

namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Двигать, ехать.</summary>
    [Node(Category = "Actions")]
    [LogicCode("transform.Position += $By * time.Delta;")]
    public sealed class Move : GraphNode
    {
        [Input]
        public Flow Do;

        [Input<Vector3>]
        [Default(0f, 0f, -1f)]
        public Vector3 By;

        [Output]
        public Flow Then;
    }
}
