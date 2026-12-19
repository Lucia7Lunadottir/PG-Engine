using System.Numerics;

namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Вперёд, направление.</summary>
    [Node(Category = "Values")]
    [LogicExpression("transform.Forward")]
    public sealed class Forward : GraphNode
    {
        [Output]
        public Vector3 Value;
    }
}
