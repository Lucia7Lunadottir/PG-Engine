namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Есть ли в массиве.</summary>
    [Node(Category = "Arrays")]
    [LogicExpression("(Array.IndexOf($Array, $Value) >= 0)")]
    public sealed class Contains : GraphNode
    {
        [Input]
        public ValueList Array;

        [Input]
        public AnyValue Value;

        [Output]
        public bool Result;
    }
}
