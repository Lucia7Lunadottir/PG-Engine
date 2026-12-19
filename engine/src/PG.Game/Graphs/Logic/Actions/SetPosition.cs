using System.Numerics;

namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Поставить, телепорт, место.</summary>
    [Node(Category = "Actions")]
    [LogicCode("transform.Position = $Position;")]
    public sealed class SetPosition : GraphNode
    {
        [Input]
        public Flow Do;

        [Input<Vector3>]
        public Vector3 Position;

        [Output]
        public Flow Then;
    }
}
