using System.Numerics;

namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Вращать, поворачивать.</summary>
    [Node(Category = "Actions")]
    [LogicCode("transform.Rotate($Degrees * time.Delta);")]
    public sealed class Turn : GraphNode
    {
        [Input]
        public Flow Do;

        [Input<Vector3>]
        [Default(0f, 90f, 0f)]
        public Vector3 Degrees;

        [Output]
        public Flow Then;
    }
}
