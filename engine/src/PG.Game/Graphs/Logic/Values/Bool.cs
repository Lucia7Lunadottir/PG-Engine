namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Узел Bool.</summary>
    [Node(Category = "Values")]
    [LogicExpression("$Value")]
    public sealed class Bool : GraphNode
    {
        [Output<bool>]
        public bool Value = true;
    }
}
