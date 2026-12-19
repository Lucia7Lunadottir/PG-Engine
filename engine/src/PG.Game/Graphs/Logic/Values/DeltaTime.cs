namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Время кадра.</summary>
    [Node(Category = "Values")]
    [LogicExpression("time.Delta")]
    public sealed class DeltaTime : GraphNode
    {
        [Output]
        public float Value;
    }
}
