using System.Numerics;

namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Разобрать вектор на X, Y, Z.</summary>
    [Node(Category = "Values")]
    public sealed class SplitVector : GraphNode
    {
        [Input]
        public Vector3 Vector;

        [Output]
        [LogicValue("($Vector).X")]
        public float X;

        [Output]
        [LogicValue("($Vector).Y")]
        public float Y;

        [Output]
        [LogicValue("($Vector).Z")]
        public float Z;
    }
}
