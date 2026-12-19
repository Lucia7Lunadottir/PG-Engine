namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Equals.</summary>
    [Node(Category = "Types", Name = "Equals")]
    [LogicExpression("PgValue.Same($A, $B)")]
    public sealed class EqualsNode : GraphNode
    {
        [Input]
        public AnyValue A;

        [Input]
        public AnyValue B;

        [Output]
        public bool Result;
    }
}
