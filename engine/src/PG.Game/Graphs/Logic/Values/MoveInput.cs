using System.Numerics;

namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Движение со стика и WASD.</summary>
    [Node(Category = "Values")]
    [LogicExpression("new Vector3(input.Move.X, 0, -input.Move.Y)")]
    [LogicNeedsInput]
    public sealed class MoveInput : GraphNode
    {
        [Output]
        public Vector3 Value;
    }
}
