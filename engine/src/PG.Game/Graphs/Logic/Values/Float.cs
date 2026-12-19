namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Число.</summary>
    [Node(Category = "Values")]
    [LogicExpression("$Value")]
    public sealed class Float : GraphNode
    {
        [Output<float>]
        public float Value = 1f;
    }
}
