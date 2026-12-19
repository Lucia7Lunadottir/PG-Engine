using System.Numerics;

namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Где объект, место.</summary>
    [Node(Category = "Values")]
    [LogicExpression("transform.Position")]
    public sealed class Position : GraphNode
    {
        [Output]
        public Vector3 Value;
    }
}
