namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Элемент массива по номеру.</summary>
    [Node(Category = "Arrays")]
    [LogicExpression("PgArray.At($Array, $Index)")]
    public sealed class GetItem : GraphNode
    {
        [Input]
        public ValueList Array;

        [Input<float>]
        public int Index;

        [Output]
        public AnyValue Value;
    }
}
