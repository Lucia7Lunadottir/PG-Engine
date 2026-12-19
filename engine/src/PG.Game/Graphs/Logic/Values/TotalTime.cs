namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Время с начала.</summary>
    [Node(Category = "Values")]
    [LogicExpression("time.Total")]
    public sealed class TotalTime : GraphNode
    {
        [Output]
        public float Value;
    }
}
